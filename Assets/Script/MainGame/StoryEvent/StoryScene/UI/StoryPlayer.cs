using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Zenject;

/// <summary>
/// 劇情流程引擎
/// </summary>
public class StoryPlayer
{
    [Inject] private IDialogueService _dialogueService;
    [Inject] private ISpriteService _spriteService;
    [Inject] private StoryStage _stage;
    [Inject] private StoryAudio _audio;

    private StoryRuntimeModel _model = new StoryRuntimeModel();
    private StoryScript _script;
    private string _chapterName;
    private int _runId;                 // 每次 Load 遞增，讓舊章節還在跑的協程自動作廢
    private bool _ended = true;         // Load 之前視為已結束
    private bool _paused;               // 彈窗（Log / 跳過確認 / 離開確認）開啟時為 true
    private bool _advanceRequested;     // 玩家點擊
    private int _currentRow;


    #region 可調參數

    public float TextCharsPerSecond { get; set; } = 30f;  // 打字速度（字／秒），0 = 一次顯示完
    public float AutoBaseDelay { get; set; } = 1.5f;     // Auto：每句基本停留秒數
    public float AutoPerCharDelay { get; set; } = 0.06f; // Auto：每個字再加多少秒
    public float SkipInterval { get; set; } = 0.05f;     // Skip：每句間隔
    public float CgWait { get; set; } = 1.5f;            // CG 指令後的等待
    public float BgWait { get; set; } = 1.0f;            // BG 指令後的等待
    #endregion

    #region 對外介面
    /// <summary>章節結束（走到 END、或確認跳過）。每次載入只會觸發一次。</summary>
    public event Action Finished;

    /// <summary>Auto 狀態被改變（包含 Player 自己關閉，例如開始 Skip 時），供 UI 同步。</summary>
    public event Action<bool> AutoChanged;

    public List<DialogueHistoryLine> History => _model.dialogueHistory;
    public int RunId => _runId;
    public void Abort(int ownerRun) { if (ownerRun == _runId) Abort(); }
    #endregion

    #region 載入與結束
    public void Load(StoryChapterConfig config)
    {
        _runId++;
        _ended = false;
        _paused = false;
        _advanceRequested = false;
        _currentRow = 0;
        _chapterName = config.chapterName;

        _script = _dialogueService.Load(config.dialogueFile);
        _spriteService.LoadFromConfig(config);
        _audio.Load(config);

        if (Debug.isDebugBuild) StoryScriptValidator.Validate(_script, _spriteService, _audio);
        _script.Report.LogToConsole();                    // 有問題的列會附檔名與 Excel 列號

        _model = new StoryRuntimeModel();   // 歷史、旗標、index 全部重來
        _stage.Reset(config.initialBackground);

        Debug.Log($"[StoryPlayer] 載入章節: {_chapterName}（{_script.Commands.Count} 個指令）");
    }

    /// <summary>正常結束章節（END 或確認跳過）。重複呼叫無效。</summary>
    public void Finish()
    {
        if (_ended) return;
        _ended = true;
        StopAutomation();

        _audio.OnChapterEnd();

        Debug.Log($"[StoryPlayer] 章節 {_chapterName} 完成");
        Finished?.Invoke();   // 處理常式可能同步呼叫下一章的 Load，所以放在最後
    }

    /// <summary>中途離開（回主選單）。不觸發 Finished。</summary>
    public void Abort()
    {
        if (_ended) return;
        _ended = true;
        StopAutomation();

        _audio.OnChapterEnd();
    }
    #endregion

    #region 輸入（Presenter 轉發）
    public void RequestAdvance()
    {
        // Auto / Skip 中的點擊不算前進，行為與舊版一致
        if (_ended || _paused || _model.isAutoPlay || _model.isSkipping) return;
        _advanceRequested = true;
    }

    public void SetAuto(bool on)
    {
        if (_model.isAutoPlay == on) return;
        _model.isAutoPlay = on;
        AutoChanged?.Invoke(on);
    }

    public void SetSkipping(bool on)
    {
        if (_model.isSkipping == on) return;
        _model.isSkipping = on;
        if (on) SetAuto(false);   // 開始快速閱讀時關閉 Auto
    }

    public void SetPaused(bool paused)
    {
        _paused = paused;
        _advanceRequested = false;   // 避免彈窗期間 / 關閉瞬間的點擊殘留
    }

    private void StopAutomation()
    {
        SetSkipping(false);
        SetAuto(false);
    }
    #endregion

    #region 主流程
    private bool IsActive(int run) => run == _runId && !_ended;

    public IEnumerator Run()
    {
        int run = _runId;
        StoryScript script = _script;
        if (script == null) yield break;

        var ctx = new RunContext(this, run);
        IReadOnlyList<StoryCommand> commands = script.Commands;

        for (int i = 0; i < commands.Count && IsActive(run); i++)
        {
            while (_paused && IsActive(run)) yield return null;
            if (!IsActive(run)) yield break;

            _currentRow = commands[i].Row;
            yield return commands[i].Execute(ctx);
        }

        if (IsActive(run)) Finish();   // 跑到最後一列自動結束，所以 END 列可有可無
    }
    #endregion

    #region 等待
    private IEnumerator WaitForNext(string text, int run)
    {
        _advanceRequested = false;   // 轉場期間的點擊不會殘留到這一句
        float elapsed = 0f;

        bool typedOut = _stage.IsTyping;
        float autoDelay = AutoBaseDelay + (typedOut ? 0f : (text?.Length ?? 0) * AutoPerCharDelay);

        while (IsActive(run))
        {
            if (!_paused)
            {
                if (_model.isSkipping)
                {
                    yield return new WaitForSeconds(SkipInterval);
                    yield break;
                }

                if (_model.isAutoPlay)
                {
                    elapsed += Time.deltaTime;
                    if (elapsed >= autoDelay) yield break;
                }
                else if (_advanceRequested)
                {
                    _advanceRequested = false;
                    if (_stage.IsTyping) _stage.CompleteText();   // 第一下：把這句補完
                    else yield break;                              // 第二下：下一句
                }
            }
            yield return null;
        }
    }

    /// <summary>固定秒數等待。Skip 時直接略過，彈窗開啟時暫停計時。</summary>
    private IEnumerator Wait(float seconds, int run)
    {
        float t = 0f;
        while (IsActive(run) && !_model.isSkipping && t < seconds)
        {
            if (!_paused) t += Time.deltaTime;
            yield return null;
        }
    }

    /// <summary>Skip 時淡入淡出時間歸零。</summary>
    private float Fade(float seconds) => _model.isSkipping ? 0f : seconds;
    #endregion

    #region 指令執行環境
    /// <summary>
    /// 綁定「這一次 Run」的執行環境。run 編號寫死在裡面，
    /// 所以章節切換後，舊協程呼叫到的等待會立刻結束，不會干擾新章節。
    /// </summary>
    private sealed class RunContext : IStoryContext
    {
        private readonly StoryPlayer _p;
        private readonly int _run;

        public RunContext(StoryPlayer player, int run)
        {
            _p = player;
            _run = run;
        }

        public StoryStage Stage => _p._stage;
        public StoryAudio Audio => _p._audio;
        public bool IsSkipping => _p._model.isSkipping;
        public float TextSpeed => _p._model.isSkipping ? 0f : _p.TextCharsPerSecond;
        public float Fade(float seconds) => _p.Fade(seconds);
        public void RecordHistory(string s, string t) { if (_p.IsActive(_run)) _p._model.AddDialogueToHistory(s, t); }
        public IEnumerator WaitForPlayer(string text) => _p.WaitForNext(text, _run);
        public IEnumerator Wait(float seconds) => _p.Wait(seconds, _run);
        public void Finish() { if (_p.IsActive(_run)) _p.Finish(); }
    }
    #endregion
}
