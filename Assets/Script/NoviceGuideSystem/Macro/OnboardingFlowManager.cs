using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Zenject;

public class QuestManager : IInitializable, IDisposable
{
    [Inject] private SignalBus _signalBus;
    [Inject] private QuestDatabaseSO _database;
    [Inject] private DiContainer _container;

    [Inject] private ProjectGameActionContext _actionContext;

    // 狀態追蹤 (未來可整合至 SaveSystem)
    private HashSet<string> _completedQuestIds = new HashSet<string>();
    private List<QuestSO> _activeQuests = new List<QuestSO>();

    // 同一個資料錯誤只警告一次，避免每次評估都洗版
    private readonly HashSet<string> _warnedKeys = new HashSet<string>();

    public IReadOnlyList<QuestSO> ActiveQuests => _activeQuests;    // 將唯讀清單公開

    // 任務系統是否被禁用
    private bool _isQuestSystemDisabled = true;


    public void Initialize()
    {
        ValidateDatabase();

        // 訂閱推進遊戲狀態的關鍵信號
        _signalBus.Subscribe<StartGameCommandSignal>(OnStartGameIntentReceived);

        _signalBus.Subscribe<GameSessionStateChangedSignal>(OnSessionStateChanged);

        _signalBus.Subscribe<GameFlagAddedSignal>(OnGameStateChanged);
        _signalBus.Subscribe<StoryChapterCompletedSignal>(OnGameStateChanged);
        _signalBus.Subscribe<BattleResolveSignal>(OnGameStateChanged);

        _signalBus.Subscribe<SceneTransitionCompletedSignal>(OnGameStateChanged);
        _signalBus.Subscribe<ChangeBattleTypeSignal>(OnGameStateChanged);
        _signalBus.Subscribe<FlowChangedSignal>(OnGameStateChanged);
        _signalBus.Subscribe<GameEndedSignal>(OnGameStateChanged);
    }

    public void Dispose()
    {
        if (_signalBus == null) return;

        _signalBus.Unsubscribe<StartGameCommandSignal>(OnStartGameIntentReceived);
        _signalBus.Unsubscribe<GameSessionStateChangedSignal>(OnSessionStateChanged);

        _signalBus.Unsubscribe<GameFlagAddedSignal>(OnGameStateChanged);
        _signalBus.Unsubscribe<StoryChapterCompletedSignal>(OnGameStateChanged);
        _signalBus.Unsubscribe<BattleResolveSignal>(OnGameStateChanged);

        _signalBus.Unsubscribe<SceneTransitionCompletedSignal>(OnGameStateChanged);
        _signalBus.Unsubscribe<ChangeBattleTypeSignal>(OnGameStateChanged);
        _signalBus.Unsubscribe<FlowChangedSignal>(OnGameStateChanged);
        _signalBus.Unsubscribe<GameEndedSignal>(OnGameStateChanged);
    }

    #region 資料驗證
    private void ValidateDatabase()
    {
        if (_database == null || _database.allQuests == null)
        {
            Debug.LogError("[QuestManager] QuestDatabaseSO 或 allQuests 為 null，任務系統不會運作。");
            return;
        }

        var seen = new HashSet<string>();
        foreach (var quest in _database.allQuests)
        {
            if (quest == null)
            {
                Debug.LogError("[QuestManager] QuestDatabaseSO.allQuests 含有空的元素。");
                continue;
            }

            if (string.IsNullOrEmpty(quest.questId))
            {
                Debug.LogError($"[QuestManager] 任務資產 '{quest.name}' 的 questId 為空。");
                continue;
            }

            // questId 重複時，其中一個完成會讓另一個被判定為「已完成」而永遠不會觸發
            if (!seen.Add(quest.questId))
            {
                Debug.LogError($"[QuestManager] 發現重複的 questId: {quest.questId}（資產 '{quest.name}'）。");
            }
        }
    }

    private void WarnOnce(string key, string message)
    {
        if (_warnedKeys.Add(key)) Debug.LogWarning(message);
    }
    #endregion

    #region 事件處理
    private void OnStartGameIntentReceived(StartGameCommandSignal signal)
    {
        if (signal.Mode == GameStartMode.DebugStart)
        {
            Debug.Log("[QuestManager] DebugStart：停用任務系統並清空任務暫存狀態");
            _isQuestSystemDisabled = true;
            ResetRuntimeState();
        }
        else if (signal.Mode == GameStartMode.NewGame)
        {
            Debug.Log("[QuestManager] 偵測到新遊戲，清空所有任務暫存狀態");

            var progress = _actionContext.TutorialProgressService;
            if (progress != null) progress.ResetProgress();
            else Debug.LogWarning("[QuestManager] TutorialProgressService 為 null，教學進度沒有被重置。");

            _isQuestSystemDisabled = false;
            ResetRuntimeState();

            // 如果 EvaluateQuests 是被其他地方同步觸發的，這裡清空後就可以正常接上判定了
        }
        else if (signal.Mode == GameStartMode.LoadGame)
        {
            Debug.Log("[QuestManager] 偵測到讀檔，還原任務狀態");

            // 先清掉上一局殘留的狀態，否則舊局的完成 / 進行中任務會混進這一局
            ResetRuntimeState();
            LoadProgress();
            _isQuestSystemDisabled = false; // 讀檔也要確保開啟
        }
        else
        {
            // 原本沒處理的模式會靜靜地讓任務系統維持關閉
            Debug.LogWarning($"[QuestManager] 未處理的 GameStartMode: {signal.Mode}，任務系統狀態不變 (目前 disabled={_isQuestSystemDisabled})。");
        }
    }

    private void ResetRuntimeState()
    {
        _completedQuestIds.Clear();
        _activeQuests.Clear();
    }

    // 訊號入口一律包 try/catch：
    // 例外若往上丟，SignalBus.Fire 會中斷，同一個 signal 後面的訂閱者（例如 TutorialStepRunner）就收不到了。
    private void OnGameStateChanged()
    {
        SafeEvaluateQuests();
    }

    private void OnSessionStateChanged(GameSessionStateChangedSignal signal)
    {
        if (signal.NextState == GameSessionState.MainMenu) return;

        if (_isQuestSystemDisabled) return;

        SafeEvaluateQuests();
    }

    private void SafeEvaluateQuests()
    {
        try
        {
            EvaluateQuests();
        }
        catch (Exception e)
        {
            Debug.LogException(e);
        }
    }

    private void EvaluateQuests()
    {
        if (_isQuestSystemDisabled) return;
        if (_database == null || _database.allQuests == null) return; // 已在 Initialize 報過錯

        #region 階段一：優先處理【主線任務】
        // 1A. 檢查進行中的任務是否完成
        for (int i = _activeQuests.Count - 1; i >= 0; i--)
        {
            var quest = _activeQuests[i];
            if (AreConditionsMet(quest.completionConditions, quest, "completionConditions"))
            {
                CompleteQuest(quest);
                return;// 狀態改變後立刻 return，因為 CompleteQuest 會重新呼叫 EvaluateQuests
            }

            Debug.Log($"[QuestManager] 正在評估進行中任務的完成條件: {quest.questId}");
        }

        // 1B. 檢查未觸發的主線是否滿足解鎖條件
        foreach (var quest in _database.allQuests)
        {
            if (quest == null) continue;
            //if (!quest.isMainQuest) continue;
            if (quest.questType == QuestType.Side) continue;
            if (_completedQuestIds.Contains(quest.questId) || _activeQuests.Contains(quest))
                continue;

            if (AreConditionsMet(quest.unlockConditions, quest, "unlockConditions"))
            {
                ActivateQuest(quest);
                return; // 每次只觸發一個任務，完成後再評估一次，確保主線優先
            }

            Debug.Log($"[QuestManager] 正在評估任務解鎖條件: {quest.questId}");
        }
        #endregion

        // 階段二：判定是否處於【主線強制接管狀態】
        bool isMainQuestActive = _activeQuests.Any(q => q.questType == QuestType.StoryMain);
        Debug.Log($"<color=cyan>[QuestManager] 狀態更新！目前是否有 StoryMain: {isMainQuestActive}。準備進入階段三支線判定...</color>");

        #region 階段三：處理【支線任務】 (背景監聽模式)
        // 3A. 檢查支線是否完成 (即使主線進行中，也允許支線在背景完成)
        for (int i = _activeQuests.Count - 1; i >= 0; i--)
        {
            var quest = _activeQuests[i];
            if (quest.questType == QuestType.Side && AreConditionsMet(quest.completionConditions, quest, "completionConditions"))
            {
                CompleteQuest(quest);
                return;
            }
        }

        // 3B. 檢查支線是否解鎖 (主線進行中時，封鎖新支線的觸發)
        if (!isMainQuestActive)
        {
            foreach (var quest in _database.allQuests)
            {
                if (quest == null) continue;
                //if (quest.isMainQuest) continue;
                if (quest.questType != QuestType.Side) continue;
                if (_completedQuestIds.Contains(quest.questId) || _activeQuests.Contains(quest)) continue;

                Debug.Log($"<color=orange>[QuestManager] 階段三：正在評估【支線】解鎖條件 - {quest.questId}</color>");

                if (AreConditionsMet(quest.unlockConditions, quest, "unlockConditions"))
                {
                    ActivateQuest(quest);
                    Debug.Log($"<color=green>[QuestManager] 【支線】條件全部滿足！準備觸發 - {quest.questId}</color>");
                    return;
                }
                else
                {
                    Debug.Log($"<color=red>[QuestManager] 【支線】{quest.questId} 的條件尚未滿足。</color>");
                }
            }
        }
        #endregion

    }
    #endregion

    private void ActivateQuest(QuestSO quest)
    {
        Debug.Log($"[QuestManager] 任務觸發: {quest.questId}");

        // 沒設完成條件的任務會在啟動後立刻被當成完成（AreConditionsMet 空陣列 = true），這通常不是預期行為
        if (quest.completionConditions == null || quest.completionConditions.Length == 0)
        {
            WarnOnce($"{quest.questId}.completion.empty",
                $"[QuestManager] 任務 {quest.questId} 沒有設定 completionConditions，啟動後會立刻被視為完成。");
        }

        _activeQuests.Add(quest);

        ExecuteActions(quest.actionsOnStart, quest, "actionsOnStart");
        EvaluateQuests(); // 觸發後可能立刻滿足完成條件，需再評估一次

        _signalBus.Fire<QuestStateChangedSignal>();
    }

    private void CompleteQuest(QuestSO quest)
    {
        Debug.Log($"[QuestManager] 任務完成: {quest.questId}");
        _activeQuests.Remove(quest);
        _completedQuestIds.Add(quest.questId);

        // 1. 先執行該任務完成時該做的動作 (包含切換場景、拉起封鎖線)
        ExecuteActions(quest.actionsOnComplete, quest, "actionsOnComplete");

        // 2. 再標記完成，發送 Signal 讓下一個 Quest 有機會觸發
        var progress = _actionContext.TutorialProgressService;
        if (progress != null)
        {
            progress.MarkStepCompleted($"QuestDone_{quest.questId}");
        }
        else
        {
            // 依賴 QuestDone_ 標記解鎖的後續任務，會因此永遠無法觸發
            WarnOnce("progress.null",
                "[QuestManager] TutorialProgressService 為 null，QuestDone_ 標記沒有寫入，依賴它的後續任務將無法解鎖。");
        }

        SaveProgress();
        EvaluateQuests(); // 完成後可能解鎖新任務，需再評估一次

        _signalBus.Fire<QuestStateChangedSignal>();
    }

    private bool AreConditionsMet(MacroConditionSO[] conditions, QuestSO owner, string fieldName)
    {
        if (conditions == null || conditions.Length == 0) return true;

        foreach (var cond in conditions)
        {
            if (cond == null)
            {
                // 空欄位會被當成「已滿足」而略過，等於悄悄少掉一個條件
                WarnOnce($"{owner.questId}.{fieldName}.null",
                    $"[QuestManager] 任務 {owner.questId} 的 {fieldName} 有空欄位（已略過，視為滿足）。請檢查 QuestSO 的 Inspector 設定！");
                continue;
            }
            if (!cond.IsConditionMet(_actionContext)) return false;
        }
        return true;
    }

    private void ExecuteActions(MacroActionSO[] actions, QuestSO owner, string fieldName)
    {
        if (actions == null) return;
        foreach (var action in actions)
        {
            if (action == null)
            {
                Debug.LogWarning($"[QuestManager] 任務 {owner.questId} 的 {fieldName} 發現空的 Action 欄位，已自動跳過。請檢查 QuestSO 的 Inspector 設定！");
                continue;
            }

            // 單一 Action 出錯不該讓任務卡在「已加入 active 但後續流程沒跑完」的半套狀態
            try
            {
                action.Execute(_actionContext);
            }
            catch (Exception e)
            {
                Debug.LogError($"[QuestManager] 任務 {owner.questId} 的 {fieldName} 執行 Action 時發生例外：");
                Debug.LogException(e);
            }
        }
    }

    #region 進度保存與讀取
    private void LoadProgress()
    {
        // 目前是空實作：讀檔不會還原任何任務進度
        WarnOnce("load.stub", "[QuestManager] LoadProgress 尚未實作，讀檔後任務進度不會被還原。");

        //_completedQuestIds.Clear();
        //_activeQuests.Clear();

        //// 1. 恢復已完成的任務
        //string compStr = PlayerPrefs.GetString("Quest_Completed", string.Empty);
        //if (!string.IsNullOrEmpty(compStr))
        //{
        //    foreach (var id in compStr.Split(','))
        //    {
        //        _completedQuestIds.Add(id);
        //    }
        //}

        //// 2. 恢復正在進行中的任務 (這點非常重要！)
        //string actStr = PlayerPrefs.GetString("Quest_Active", string.Empty);
        //if (!string.IsNullOrEmpty(actStr))
        //{
        //    var activeIds = new HashSet<string>(actStr.Split(','));
        //    foreach (var quest in _database.allQuests)
        //    {
        //        if (activeIds.Contains(quest.questId))
        //        {
        //            _activeQuests.Add(quest);

        //            // 關鍵核心：
        //            // 因為玩家是中途讀檔進來的，我們必須重新執行一次任務的「開始動作」
        //            // 例如：鎖定路由 (LockRouting)、生成特定怪物、重設 UI 高光等，確保場景狀態與任務吻合
        //            ExecuteActions(quest.actionsOnStart, quest, "actionsOnStart");
        //        }
        //    }
        //}
    }

    private void SaveProgress()
    {
        WarnOnce("save.stub", "[QuestManager] SaveProgress 尚未實作，任務進度不會被保存。");

        //// 儲存已完成的任務 ID (例如 "Quest_01,Quest_02")
        //PlayerPrefs.SetString("Quest_Completed", string.Join(",", _completedQuestIds));

        //// 儲存正在進行中的任務 ID
        //PlayerPrefs.SetString("Quest_Active", string.Join(",", _activeQuests.Select(q => q.questId)));

        //PlayerPrefs.Save();
    }
    #endregion
}

public struct LockRoutingSignal { }
public struct UnlockRoutingSignal { }

public struct QuestStateChangedSignal { }