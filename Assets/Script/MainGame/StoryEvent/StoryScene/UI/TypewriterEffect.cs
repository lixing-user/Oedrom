using System;
using System.Collections;
using TMPro;
using UnityEngine;

/// <summary>
/// 打字機效果（逐字顯示），做在 TMP_Text 上。
///
/// 原理：整段文字一次設定給 TMP，再用 maxVisibleCharacters 控制「目前顯示到第幾個字」。
///   - TMP 一開始就排好版，打字過程中不會因為字變多而重新換行、跳動
///   - &lt;color&gt; 這類富文字標籤不會被算成字數
///
/// 不繼承 MonoBehaviour：需要一個 host（通常是 View 自己）來執行協程。
/// 劇情與教學對話框都可以共用。
/// </summary>
public sealed class TypewriterEffect
{
    // 這些字出現之後，多停一下，讀起來比較有節奏
    private const string PauseChars = "，。！？、；：…,.!?;:";

    private readonly TMP_Text _text;
    private readonly MonoBehaviour _host;
    private Coroutine _routine;

    /// <summary>逗號、句號等符號之後多停幾秒。0 = 不停。</summary>
    public float PunctuationPause { get; set; } = 0.12f;

    /// <summary>正在逐字顯示中（還沒打完）。</summary>
    public bool IsTyping { get; private set; }

    /// <summary>整句打完（自然打完，或被 Complete() 補完）時觸發。</summary>
    public event Action Completed;

    public TypewriterEffect(TMP_Text text, MonoBehaviour host)
    {
        _text = text;
        _host = host;
    }

    /// <summary>設定文字並開始顯示。charsPerSecond 小於等於 0 代表一次顯示完。</summary>
    public void Play(string content, float charsPerSecond)
    {
        StopRoutine();
        IsTyping = false;   // 被打斷的上一句不算「打完」，不觸發 Completed

        _text.text = content ?? string.Empty;

        // 文字物件被隱藏時 TMP 不會排版，拿不到字數，直接顯示全部即可
        bool instant = charsPerSecond <= 0f
                       || string.IsNullOrEmpty(content)
                       || !_text.isActiveAndEnabled;
        if (instant)
        {
            _text.maxVisibleCharacters = int.MaxValue;
            return;
        }

        IsTyping = true;
        _routine = _host.StartCoroutine(TypeRoutine(charsPerSecond));
    }

    /// <summary>立刻把目前這句顯示完。沒有在打字時不做事。</summary>
    public void Complete()
    {
        if (!IsTyping) return;
        StopRoutine();
        Finish();
    }

    private IEnumerator TypeRoutine(float charsPerSecond)
    {
        _text.maxVisibleCharacters = 0;
        _text.ForceMeshUpdate();                       // 立刻排版，才拿得到字數
        TMP_TextInfo info = _text.textInfo;
        int total = info.characterCount;

        if (total <= 0)
        {
            Finish();
            yield break;
        }

        float secondsPerChar = 1f / charsPerSecond;
        float budget = 0f;   // 「可以花在顯示字上的時間」，每個 frame 累積，顯示一個字就扣掉它的成本
        int shown = 0;

        while (shown < total)
        {
            budget += Time.deltaTime;

            while (shown < total)
            {
                float cost = secondsPerChar;

                // 前一個字是標點的話，這個字之前多停一下
                if (shown > 0 && PunctuationPause > 0f &&
                    PauseChars.IndexOf(info.characterInfo[shown - 1].character) >= 0)
                    cost += PunctuationPause;

                if (budget < cost) break;
                budget -= cost;
                shown++;
            }

            _text.maxVisibleCharacters = shown;
            yield return null;
        }

        Finish();
    }

    private void Finish()
    {
        _text.maxVisibleCharacters = int.MaxValue;
        _routine = null;
        bool wasTyping = IsTyping;
        IsTyping = false;
        if (wasTyping) Completed?.Invoke();
    }

    private void StopRoutine()
    {
        if (_routine == null) return;
        _host.StopCoroutine(_routine);
        _routine = null;
    }
}
