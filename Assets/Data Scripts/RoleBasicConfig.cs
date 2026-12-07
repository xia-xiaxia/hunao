using System;
using UnityEngine;

/// <summary>运动状态：静止、游动、冲刺、死亡。每种状态对应一组生理参数。</summary>
public enum DiverMotion { Idle, Swimming, Sprinting, Dead }

[Serializable]
public struct DiverMotionRates
{
    [Tooltip("当前状态的基础耗气量（pt/s），每秒从正在使用的气罐扣除。")]
    [Min(0)] public float gasPerSecond;
    [Tooltip("在基础心率上加减的数值（次/分）。例如基础 90、游动 +10，实际为 100。")]
    public float heartRateOffset;
    [Tooltip("碳酸值每秒变化量。正数表示积累，负数表示恢复。")]
    public float carbonPerSecond;

    public DiverMotionRates(float gas, float heart, float carbon)
    {
        gasPerSecond = gas;
        heartRateOffset = heart;
        carbonPerSecond = carbon;
    }
}

/// <summary>同类潜水员共用的初始配置。每名玩家的实时属性保存在 RoleBasicData。</summary>
[CreateAssetMenu(menuName = "Cave Diving/Role Basic Config")]
public sealed class RoleBasicConfig : ScriptableObject
{
    [Header("潜水装备")]
    [Tooltip("每个气罐的满罐容量（pt）。数组长度是气罐数；下标 0 为主罐，1 为副罐。")]
    [SerializeField] private int[] tankCapacities = { 3000, 3000 };
    [Tooltip("装备的氮醉触发深度（米）。供深度效果读取；当前基础结算只计算氮醉变化率。")]
    [Min(0)] public float narcosisTriggerDepth = 55f;

    [Header("游动速度（米/秒）")]
    [Tooltip("普通游动速度，1 个 Unity 单位按 1 米计算。")]
    [Min(0)] public float swimSpeed = 2f;
    [Tooltip("移动中按住 Shift 时的游速（米/秒）。")]
    [Min(0)] public float sprintSpeed = 4f;

    [Header("运动状态对耗气、心率和碳酸的影响")]
    [Tooltip("静止时使用的基础参数。")]
    public DiverMotionRates idle = new DiverMotionRates(10, 0, -20);
    [Tooltip("游动时使用的基础参数。")]
    public DiverMotionRates swimming = new DiverMotionRates(20, 10, -10);
    [Tooltip("冲刺时使用的基础参数。")]
    public DiverMotionRates sprinting = new DiverMotionRates(40, 20, 10);
    [Tooltip("死亡时使用的基础参数。")]
    public DiverMotionRates dead = new DiverMotionRates(0, -180, -30);

    [Header("生理属性与深度")]
    [Tooltip("基础心率（次/分）。实际值还会叠加运动和效果修正。")]
    [Range(0, 160)] public int baseHeartRate = 90;
    [Tooltip("碳酸值上限，角色从 0 开始累积。")]
    [Min(0)] public float maxCarbon = 300f;
    [Tooltip("氮醉值上限，角色从 0 开始累积。")]
    [Min(0)] public float maxNarcosis = 300f;
    [Tooltip("氮醉值每秒的基础变化量；-1 表示每秒自然恢复 1 点，最低降至 0。")]
    public float baseNarcosisPerSecond = -1f;
    [Tooltip("深度读数下限（米）。出生位置为 0，负值表示位于出生水面之上。")]
    public float minimumDepth = -5f;
    [Tooltip("深度读数上限（米）。这个数值只限制读数，角色的物理位置由移动组件控制。")]
    public float maximumDepth = 400f;

    public int TankCount => tankCapacities.Length;
    public int GetTankCapacity(int index) => tankCapacities[index];

    public DiverMotionRates GetRates(DiverMotion motion)
    {
        switch (motion)
        {
            case DiverMotion.Idle: return idle;
            case DiverMotion.Swimming: return swimming;
            case DiverMotion.Sprinting: return sprinting;
            case DiverMotion.Dead: return dead;
            default: throw new ArgumentOutOfRangeException(nameof(motion));
        }
    }

    private void OnValidate()
    {
        if (tankCapacities == null || tankCapacities.Length == 0)
            tankCapacities = new[] { 3000 };
        for (int i = 0; i < tankCapacities.Length; i++)
            tankCapacities[i] = Mathf.Max(1, tankCapacities[i]);
        minimumDepth = Mathf.Min(0, minimumDepth);
        maximumDepth = Mathf.Max(0, maximumDepth);
    }
}
