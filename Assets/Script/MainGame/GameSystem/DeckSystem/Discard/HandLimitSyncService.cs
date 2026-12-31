using System;
using UnityEngine;
using Zenject;

// Application/Hand/HandLimitSyncService.cs
public class HandLimitSyncService : IInitializable, IDisposable
{
    private readonly SignalBus _signalBus;
    private readonly IHandService _handService;

    public HandLimitSyncService(
        SignalBus signalBus,
        IHandService handService)
    {
        _signalBus = signalBus;
        _handService = handService;
    }

    public void Initialize()
    {
        _signalBus.Subscribe<ResourceChangedSignal>(OnResourceChanged);

        // 啟動時主動同步一次；無論 PlayerResourceService 先或後 Initialize 都會對齊：
        // - 若 Resource 先初始化：這裡直接同步到正確初始值
        // - 若 Resource 後初始化：ResourceChangedSignal 觸發時會再同步一次
        _handService.SyncHandLimit();

        Debug.Log($"[HandLimitSyncService] 初始化完成，目前手牌上限：{_handService.GetMaxHandSize()}");
    }

    public void Dispose()
    {
        _signalBus?.TryUnsubscribe<ResourceChangedSignal>(OnResourceChanged);
    }

    private void OnResourceChanged(ResourceChangedSignal signal)
    {
        // 請確認 ResourceChangedSignal 的欄位名稱是否為 Type（若為 VariableType / ResourceType 請對應調整）
        if (signal.Type != VariableType.popularity) return;

        _handService.SyncHandLimit();

        if (_handService.IsOverHandLimit())
        {
            Debug.Log($"[HandLimitSyncService] 民心變動後手牌超額：目前 {_handService.GetCurrentHandCount()}/{_handService.GetMaxHandSize()}（超額 {_handService.GetOverflowCount()} 張），將於 MGF ResolutionPhase 結算");
        }
    }
}