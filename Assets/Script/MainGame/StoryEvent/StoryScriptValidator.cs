using System.Collections.Generic;


/// <summary>載入時驗證用：指令自己檢查引用的角色 / 背景 / CG 是否存在。</summary>
public interface IStoryValidator
{
    bool HasCharacter(string name);
    bool HasBackground(string name);
    bool HasCg(string name);
    bool HasBgm(string name);
    bool HasSfx(string name);
    void Warning(StoryCommand command, string message);
    void Error(StoryCommand command, string message);
}

/// <summary>
/// 載入後驗證：請每個指令檢查自己引用的角色 / 背景 / CG 是否存在於 StoryChapterConfig。
/// 必須在 ISpriteService.LoadFromConfig 之後呼叫。
/// 同樣的訊息只報一次（例如同一個角色找不到立繪，不會每句台詞都報）。
/// </summary>
public sealed class StoryScriptValidator : IStoryValidator
{
    private readonly ISpriteService _sprites;
    private readonly StoryLoadReport _report;
    private readonly StoryAudio _audio;
    private readonly HashSet<string> _seen = new();

    private StoryScriptValidator(ISpriteService sprites, StoryLoadReport report, StoryAudio audio)
    {
        _sprites = sprites;
        _report = report;
        _audio = audio;
    }

    public static void Validate(StoryScript script, ISpriteService sprites, StoryAudio audio)
    {
        var validator = new StoryScriptValidator(sprites, script.Report, audio);
        foreach (StoryCommand command in script.Commands)
            command.Validate(validator);
    }

    public bool HasCharacter(string name) => !string.IsNullOrEmpty(name) && _sprites.GetCharacterSprite(name) != null;
    public bool HasBackground(string name) => !string.IsNullOrEmpty(name) && _sprites.GetBackgroundSprite(name) != null;
    public bool HasCg(string name) => !string.IsNullOrEmpty(name) && _sprites.GetCGSprite(name) != null;
    public bool HasBgm(string name) => _audio.HasBgm(name);
    public bool HasSfx(string name) => _audio.HasSfx(name);

    public void Warning(StoryCommand command, string message)
    {
        if (_seen.Add(message)) _report.Warning(command.Source, command.Row, message);
    }

    public void Error(StoryCommand command, string message)
    {
        if (_seen.Add(message)) _report.Error(command.Source, command.Row, message);
    }
}
