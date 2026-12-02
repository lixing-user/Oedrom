using UnityEngine;

public enum CharacterSpritePosition
{
    Left,
    Right,
    Center,
    None // 用於角色離場或無站位
}

public enum CharacterSpriteSize { Normal, Large }

public enum DialogueEffect
{
    None,   // 無特效
    Think,  // 思考模式（唯獨說話者亮）
    Mask,    // 全遮罩模式（所有人與背景都變暗）
}

public enum CharacterTransition
{
    Fade,       // 預設：原地緩進緩出
    SlideLeft,  // 從左滑入 / 往左滑出
    SlideRight, // 從右滑入 / 往右滑出
    SlideDown,  // 從上滑入 / 往下滑出
}