using System;
using System.Collections.Generic;
using UnityEngine;


[CreateAssetMenu(fileName = "StoryChapterConfig", menuName = "Story/ChapterConfig")]
public class StoryChapterConfig : ScriptableObject
{
    public string chapterId;
    public string chapterName;


    [Header("對話資料")]
    public TextAsset dialogueFile; // CSV 檔案


    [Header("視覺資源")]
    public string initialBackground;
    public List<BackgroundSprite> backgroundSprite;
    public List<CharacterProfileSO> characterProfiles;
    public List<CGSprite> cgSprites;


    [Header("音訊資源")]
    [Tooltip("章節開始時自動播放的 BGM（對應 bgmClips 的名稱）。留空 = 不改變目前的音樂。")]
    public string initialBgm;
    public List<AudioClipEntry> bgmClips;
    public List<AudioClipEntry> sfxClips;


    [Header("章節流程")]
    public StoryPhaseType[] phaseSequence; // 定義該章節的階段順序


    [Header("章節結束後")]
    public StoryChapterConfig nextChapter;
}


[Serializable]
public class BackgroundSprite
{
    public string backgroundName;
    public Sprite sprite;
}

[Serializable]
public class CGSprite
{
    public string cgName;
    public Sprite sprite;
}