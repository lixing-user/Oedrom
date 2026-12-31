using System;
using UnityEngine;
using Zenject;

public enum VariableType
{
    morale,
    popularity,
    supply,
    coin
}

public interface IResourceManager
{
    // === 通用方法 ===
    void InitializeVariables();
    void UpdateVariable(VariableType type, float amount);
    float GetVariable(VariableType type);
    float GetMaxValue(VariableType type);
    int GetDynamicPrice(int basePrice);

    // === 補給業務 ===
    void ApplyTurnStartEffects();
    void ReplenishSupply(float amount);
    bool DeductSupply(int amount);
    bool CanAffordSupply(int amount);

    // === 金幣業務 ===
    bool TryPurchaseItem(int itemPrice);
    void RewardCoin(float amount); // 戰鬥勝利、賣出卡牌獲得金幣
    bool TrySpendCoin(float amount); // 其他花費（如修復卡牌）

    // === 軍心業務 ===
    void IncreaseeMorale(float amount); // 提升軍心（如事件選項）
    void DecreaseMorale(float amount); // 降低軍心（如搶劫失敗、補給耗盡）
    bool CanAffordMorale(float amount); // 檢查是否有足夠軍心（如事件選項）
    bool TrySpendMorale(float amount);

    // === 民心業務 ===
    void IncreasePopularity(float amount);
    void DecreasePopularity(float amount);
    bool CanAffordPopularity(float amount);
    bool TrySpendPopularity(float amount);
}