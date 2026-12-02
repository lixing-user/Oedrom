using System;
using System.Collections;
using UnityEngine;

#region 介面
/// <summary>指令執行時能用到的東西。由 StoryPlayer 實作，指令不認識 Presenter / View。</summary>
public interface IStoryContext
{
    StoryStage Stage { get; }
    StoryAudio Audio { get; }
    bool IsSkipping { get; }

    /// <summary>預設的打字速度（字／秒）。Skip 時為 0（一次顯示完）。</summary>
    float TextSpeed { get; }

    /// <summary>淡入淡出秒數；Skip 時回傳 0。</summary>
    float Fade(float seconds);

    void RecordHistory(string speaker, string text);

    /// <summary>等玩家點擊 / Auto 計時 / Skip 間隔。目前只有對白會呼叫。</summary>
    IEnumerator WaitForPlayer(string text);

    /// <summary>固定秒數等待（Skip 時略過，彈窗開啟時暫停計時）。</summary>
    IEnumerator Wait(float seconds);

    void Finish();
}
#endregion

#region 基底
/// <summary>
/// 一列劇本 = 一個指令。新增指令的步驟：
/// 1. 寫一個繼承 StoryCommand 的類別，提供 static Create(StoryRow)，格式有誤時回報並回傳 null
/// 2. 在 StoryScriptLoader 的註冊表加一行
/// </summary>
public abstract class StoryCommand
{
    public string Source { get; set; }   // 來源檔名
    public int Row { get; set; }         // Excel 列號

    public abstract IEnumerator Execute(IStoryContext ctx);

    public virtual void Validate(IStoryValidator validator) { }

    public override string ToString() => $"{GetType().Name} ({Source} 第 {Row} 列)";
}
#endregion

#region 對白 #
public sealed class SayCommand : StoryCommand
{
    private readonly string _speaker;
    private readonly string _content;
    private readonly CharacterSpritePosition _position;
    private readonly DialogueEffect _effect;
    private readonly CharacterSpriteSize? _size;
    private readonly float? _speedOverride;   // 沒寫 speed 就用全域預設

    private SayCommand(StoryRow row)
    {
        _speaker = row.Character;
        _content = row.Content;
        _position = row.Position;
        _effect = row.Effect;
        _size = row.Size();
        _speedOverride = row.Has("speed") ? row.Float("speed", 0f) : (float?)null;
    }

    public static StoryCommand Create(StoryRow row)
    {
        row.CheckKeys("size", "speed");
        if (string.IsNullOrEmpty(row.Content))
            row.Warning("對白內容是空的");
        return new SayCommand(row);
    }

    public override IEnumerator Execute(IStoryContext ctx)
    {
        StoryStage stage = ctx.Stage;

        // 位置欄空白時，沿用說話者目前在台上的位置，Think 才找得到該亮的人
        CharacterSpritePosition activePos = _position != CharacterSpritePosition.None
            ? _position
            : stage.FindCharacter(_speaker) ?? CharacterSpritePosition.None;

        stage.SetEffect(_effect, activePos);
        ctx.RecordHistory(_speaker, _content);

        // Skip 時一律一次顯示完；否則這一句的 speed 優先，沒寫就用全域預設
        float charsPerSecond = ctx.IsSkipping ? 0f : (_speedOverride ?? ctx.TextSpeed);
        stage.Say(_speaker, _content, charsPerSecond);

        if (_position != CharacterSpritePosition.None)
            stage.ShowCharacter(_speaker, _position, _size);

        yield return ctx.WaitForPlayer(_content);   // 唯一等玩家 / Auto / Skip 的地方
    }

    public override void Validate(IStoryValidator v)
    {
        if (_position == CharacterSpritePosition.None) return;   // 畫外音或旁白，不需要立繪

        if (string.IsNullOrEmpty(_speaker))
            v.Warning(this, "有填位置，但沒有人物");
        else if (!v.HasCharacter(_speaker))
            v.Warning(this, $"角色 '{_speaker}' 找不到立繪（檢查 CharacterProfile 的名稱或別名）");
    }
}
#endregion

#region 背景 BG
public sealed class BackgroundCommand : StoryCommand
{
    private readonly string _name;
    private readonly float _fade;
    private readonly float _wait;
    private readonly bool _keepStage;

    private BackgroundCommand(StoryRow row)
    {
        _name = row.Content;
        _fade = row.Float("dur", 1.0f);          // 淡入淡出秒數
        _wait = row.Float("wait", 1.0f);         // 換背景後等多久才進下一列
        _keepStage = row.Bool("keep", false);    // keep=true：不清場（預設換背景會清空立繪）
    }

    public static StoryCommand Create(StoryRow row)
    {
        row.CheckKeys("dur", "wait", "keep");
        if (string.IsNullOrEmpty(row.Content))
        {
            row.Error("BG 缺少背景名稱（內容欄），這一列已略過");
            return null;
        }
        return new BackgroundCommand(row);
    }

    public override IEnumerator Execute(IStoryContext ctx)
    {
        if (!_keepStage) ctx.Stage.ClearAllCharacters();   // 換背景 = 換場（維持舊行為）
        ctx.Stage.HideCG(ctx.Fade(0.5f));
        ctx.Stage.ChangeBackground(_name, ctx.Fade(_fade));
        yield return ctx.Wait(_wait);
    }

    public override void Validate(IStoryValidator v)
    {
        if (!v.HasBackground(_name))
            v.Error(this, $"找不到背景 '{_name}'（檢查 StoryChapterConfig 的 backgroundSprite）");
    }
}
#endregion

#region CG
public sealed class CgCommand : StoryCommand
{
    private readonly string _name;
    private readonly bool _off;
    private readonly float _fade;
    private readonly float _wait;

    private CgCommand(StoryRow row)
    {
        _name = row.Content;
        // 內容空白、None、Off 都代表「關閉 CG」
        _off = string.IsNullOrEmpty(_name)
               || _name.Equals("None", StringComparison.OrdinalIgnoreCase)
               || _name.Equals("Off", StringComparison.OrdinalIgnoreCase);
        _fade = row.Float("dur", 1.0f);
        _wait = row.Float("wait", 1.5f);
    }

    public static StoryCommand Create(StoryRow row)
    {
        row.CheckKeys("dur", "wait");
        return new CgCommand(row);
    }

    public override IEnumerator Execute(IStoryContext ctx)
    {
        if (_off) ctx.Stage.HideCG(ctx.Fade(_fade));
        else ctx.Stage.ShowCG(_name, ctx.Fade(_fade));
        yield return ctx.Wait(_wait);
    }

    public override void Validate(IStoryValidator v)
    {
        if (!_off && !v.HasCg(_name))
            v.Error(this, $"找不到 CG '{_name}'（檢查 StoryChapterConfig 的 cgSprites）");
    }
}
#endregion

#region BGM
/// <summary>
/// 換背景音樂。內容欄寫 BGM 名稱；寫 none（或留空）= 停止。
/// 參數：dur = 淡入淡出秒數（預設 1）、vol = 音量 0~1（預設 1）
///
/// BGM,,Battle_01,,,dur=1.5;vol=0.8
/// BGM,,none,,,dur=2
///
/// 不阻擋劇本往下跑。Skip 時不淡入淡出，但音樂仍會切換：
/// 它是「狀態」，快進之後不能留下錯的音樂。
/// </summary>
public sealed class BgmCommand : StoryCommand
{
    private readonly string _name;
    private readonly bool _off;
    private readonly float _fade;
    private readonly float _volume;

    private BgmCommand(StoryRow row)
    {
        _name = row.Content;
        _off = StoryAudio.IsOff(_name);
        _fade = row.Float("dur", 1.0f);
        _volume = Mathf.Clamp01(row.Float("vol", 1.0f));
    }

    public static StoryCommand Create(StoryRow row)
    {
        row.CheckKeys("dur", "vol");
        return new BgmCommand(row);
    }

    public override IEnumerator Execute(IStoryContext ctx)
    {
        float fade = ctx.Fade(_fade);   // Skip 時為 0

        if (_off) ctx.Audio.StopBgm(fade);
        else ctx.Audio.PlayBgm(_name, fade, _volume);

        yield break;
    }

    public override void Validate(IStoryValidator v)
    {
        if (!_off && !v.HasBgm(_name))
            v.Error(this, $"找不到 BGM '{_name}'（檢查 StoryChapterConfig 的 bgmClips）");
    }
}
#endregion

#region 音效 SFX
public sealed class SfxCommand : StoryCommand
{
    //private readonly string _name;
    //private readonly float _fade;
    //private SfxCommand(StoryRow row)
    //{
    //    _name = row.Content;
    //    _fade = row.Float("dur", 0.5f);
    //}
    //public static StoryCommand Create(StoryRow row)
    //{
    //    row.CheckKeys("dur");
    //    return new SfxCommand(row);
    //}
    public override IEnumerator Execute(IStoryContext ctx)
    {
        //if (string.IsNullOrEmpty(_name))
        //    ctx.Stage.StopSfx(ctx.Fade(_fade));
        //else
        //    ctx.Stage.PlaySfx(_name, ctx.Fade(_fade));
        yield break;
    }
    //public override void Validate(IStoryValidator v)
    //{
    //    if (!string.IsNullOrEmpty(_name) && !v.HasSfx(_name))
    //        v.Error(this, $"找不到音效 '{_name}'（檢查 StoryChapterConfig 的 sfxClips）");
    //}
}
#endregion

#region 角色進場 ENTER
public sealed class EnterCommand : StoryCommand
{
    private readonly string _name;
    private readonly CharacterSpritePosition _position;
    private readonly CharacterSpriteSize? _size;
    private readonly CharacterTransition _transition;

    private EnterCommand(StoryRow row)
    {
        _name = row.Character;
        _position = row.Position;
        _size = row.Size();
        _transition = row.Transition();
    }

    public static StoryCommand Create(StoryRow row)
    {
        row.CheckKeys("size", "anim");
        if (string.IsNullOrEmpty(row.Character))
        {
            row.Error("ENTER 缺少人物，這一列已略過");
            return null;
        }
        if (row.Position == CharacterSpritePosition.None)
        {
            row.Error($"ENTER '{row.Character}' 缺少位置（left / center / right），這一列已略過");
            return null;
        }
        return new EnterCommand(row);
    }

    public override IEnumerator Execute(IStoryContext ctx)
    {
        ctx.Stage.ShowCharacter(_name, _position, _size, _transition);
        yield break;
    }

    public static CharacterTransition ParseTransition(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return CharacterTransition.Fade;
        if (raw.Equals("SlideLeft", StringComparison.OrdinalIgnoreCase)) return CharacterTransition.SlideLeft;
        if (raw.Equals("SlideRight", StringComparison.OrdinalIgnoreCase)) return CharacterTransition.SlideRight;
        if (raw.Equals("SlideDown", StringComparison.OrdinalIgnoreCase)) return CharacterTransition.SlideDown;
        return CharacterTransition.Fade;
    }

    public override void Validate(IStoryValidator v)
    {
        if (!v.HasCharacter(_name))
            v.Error(this, $"ENTER 的角色 '{_name}' 找不到立繪（檢查 CharacterProfile 的名稱或別名）");
    }
}
#endregion

#region 角色離場 LEAVE
public sealed class LeaveCommand : StoryCommand
{
    private readonly string _name;
    private readonly CharacterTransition _transition;

    private LeaveCommand(StoryRow row) 
    { 
        _name = row.Character;
        _transition = row.Transition();
    }

    public static StoryCommand Create(StoryRow row)
    {
        row.CheckKeys("anim");
        if (string.IsNullOrEmpty(row.Character))
        {
            row.Error("LEAVE 缺少人物，這一列已略過");
            return null;
        }
        return new LeaveCommand(row);
    }

    public override IEnumerator Execute(IStoryContext ctx)
    {
        if (!ctx.Stage.RemoveCharacter(_name, _transition))
            Debug.LogWarning($"[Story] {Source}（第 {Row} 列）LEAVE：'{_name}' 不在場上");
        yield break;
    }
}
#endregion

#region 震動 SHAKE
public sealed class ShakeCommand : StoryCommand
{
    private readonly float _duration;
    private readonly float _strength;

    private ShakeCommand(StoryRow row)
    {
        _duration = row.Float("dur", 0.5f);
        _strength = row.Float("str", 20f);
    }

    public static StoryCommand Create(StoryRow row)
    {
        row.CheckKeys("dur", "str");
        return new ShakeCommand(row);
    }

    public override IEnumerator Execute(IStoryContext ctx)
    {
        // Skip 狀態下不播震動
        if (!ctx.IsSkipping)
        {
            ctx.Stage.ShakeScreen(_duration, _strength);
        }
        yield break; // 震動不阻擋劇本往下跑，若需要等待可改為 yield return ctx.Wait(_duration);
    }
}
#endregion

#region 結束 END
/// <summary>章節結束。可省略：劇本跑到最後一列時 Player 會自動結束。</summary>
public sealed class EndCommand : StoryCommand
{
    private EndCommand() { }

    public static StoryCommand Create(StoryRow row)
    {
        row.CheckKeys();
        return new EndCommand();
    }

    public override IEnumerator Execute(IStoryContext ctx)
    {
        ctx.Finish();
        yield break;
    }
}
#endregion
