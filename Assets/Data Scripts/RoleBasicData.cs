using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>单个效果对潜水员的加法修正。移除效果时，同时撤销它贡献的各项数值。</summary>
public struct DiverStatModifier
{
    /// <summary>耗气修正（pt/s）。正数使当前气罐消耗更快。</summary>
    public float gasPerSecond;
    /// <summary>实际心率的偏移量（次/分）。</summary>
    public float heartRate;
    /// <summary>碳酸变化率修正（点/秒）。正数增加积累或减慢恢复。</summary>
    public float carbonPerSecond;
    /// <summary>氮醉变化率修正（点/秒），与自然恢复相加。</summary>
    public float narcosisPerSecond;
}

[DisallowMultipleComponent]
[RequireComponent(typeof(DiverStateMachine))]
public sealed class RoleBasicData : MonoBehaviour
{
    [Tooltip("角色基础配置。可拖入 DefaultDiver；多个玩家可以引用同一份配置。")]
    [SerializeField] private RoleBasicConfig config;
    private readonly Dictionary<object, DiverStatModifier> modifiers = new Dictionary<object, DiverStatModifier>();
    private DiverStatModifier offsets;
    // 每名角色各自分配的气罐余量，顺序与配置中的气罐容量一致。
    private float[] tankRemaining;
    private float surfaceY;
    private DiverStateMachine stateMachine;

    // 其他组件可在本组件 Awake 之前查询状态。
    private DiverStateMachine States => stateMachine != null ? stateMachine : (stateMachine = GetComponent<DiverStateMachine>());

    /// <summary>该角色引用的共享配置。</summary>
    public RoleBasicConfig Config => config;
    /// <summary>初始化完成并分配气罐后为 true，此时可以查询气量。</summary>
    public bool IsReady => tankRemaining != null;
    /// <summary>当前运动状态。移动组件用它驱动耗气、心率和碳酸结算。</summary>
    public DiverMotion Motion => States.Current;
    /// <summary>正在使用的气罐下标，从 0 开始。</summary>
    public int ActiveTankIndex { get; private set; }
    /// <summary>这名角色携带的气罐数。</summary>
    public int TankCount => tankRemaining.Length;
    /// <summary>当前使用的气罐余量（pt），供单罐仪表读取。</summary>
    public float CurrentTankGas => tankRemaining[ActiveTankIndex];
    /// <summary>角色当前碳酸值（点），在 0 和配置上限之间逐步累积或恢复。</summary>
    public float Carbon { get; private set; }
    /// <summary>角色当前氮醉值（点），由实际氮醉变化率累积。</summary>
    public float Narcosis { get; private set; }
    /// <summary>相对出生水面的深度（米）。向下为正，返回值受配置上下限约束。</summary>
    public float Depth => Mathf.Clamp(surfaceY - transform.position.y, config.minimumDepth, config.maximumDepth);

    /// <summary>所有气罐剩余气量之和（pt）。仅切换气罐不会改变这个值。</summary>
    public float TotalGas
    {
        get
        {
            float total = 0f;
            foreach (float amount in tankRemaining) total += amount;
            return total;
        }
    }

    /// <summary>实际耗气速率（pt/s）。已包含效果修正；死亡时为 0。</summary>
    public float GasPerSecond => Motion == DiverMotion.Dead ? 0f :
        Mathf.Max(0f, config.GetRates(Motion).gasPerSecond + offsets.gasPerSecond);
    /// <summary>实际心率（次/分），限制在 0–160；显示用的随机波动由 UI 单独处理。</summary>
    public float HeartRate => Motion == DiverMotion.Dead ? 0f :
        Mathf.Clamp(config.baseHeartRate + config.GetRates(Motion).heartRateOffset + offsets.heartRate, 0f, 160f);
    /// <summary>当前碳酸净变化率（点/秒），等于运动状态基础值加效果修正。</summary>
    public float CarbonPerSecond => config.GetRates(Motion).carbonPerSecond + offsets.carbonPerSecond;
    /// <summary>当前氮醉净变化率（点/秒），负值表示恢复。</summary>
    public float NarcosisPerSecond => config.baseNarcosisPerSecond + offsets.narcosisPerSecond;

    /// <summary>当前罐余量从正数降至 0 时触发一次，参数为耗尽的罐号。用 TotalGas 判断是否还有备用气体。</summary>
    public event Action<int> TankEmptied;
    /// <summary>切罐成功后触发，参数为新使用的气罐下标。</summary>
    public event Action<int> TankSwitched;

    private void Awake()
    {
        if (config == null)
        {
            Debug.LogError("Assign a RoleBasicConfig to the diver.", this);
            enabled = false;
            return;
        }

        surfaceY = transform.position.y;
        tankRemaining = new float[config.TankCount];
        for (int i = 0; i < tankRemaining.Length; i++)
            tankRemaining[i] = config.GetTankCapacity(i);
    }

    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        int tank = ActiveTankIndex;
        float previous = tankRemaining[tank];
        tankRemaining[tank] = Mathf.Max(0f, previous - GasPerSecond * dt);
        Carbon = Mathf.Clamp(Carbon + CarbonPerSecond * dt, 0f, config.maxCarbon);
        Narcosis = Mathf.Clamp(Narcosis + NarcosisPerSecond * dt, 0f, config.maxNarcosis);

        if (previous > 0f && tankRemaining[tank] == 0f)
            TankEmptied?.Invoke(tank);
    }

    /// <summary>读取指定气罐的剩余气量（pt），下标范围为 0 至 TankCount − 1。</summary>
    public float GetTankGas(int index) => tankRemaining[index];

    /// <summary>在切罐 QTE 成功后调用。只有目标罐有效且有余量时才切换，返回值表示是否成功。</summary>
    public bool TrySwitchTank(int targetIndex)
    {
        if (!IsReady || Motion == DiverMotion.Dead || targetIndex < 0 || targetIndex >= TankCount ||
            targetIndex == ActiveTankIndex || tankRemaining[targetIndex] <= 0f)
            return false;

        ActiveTankIndex = targetIndex;
        TankSwitched?.Invoke(targetIndex);
        return true;
    }

    /// <summary>切换运动状态；角色死亡后保持死亡状态。</summary>
    public void SetMotion(DiverMotion motion)
    {
        States.TryTransition(motion);
    }

    /// <summary>以来源对象区分效果。同一来源重复设置会覆盖旧值，不同来源的修正可叠加。</summary>
    public void SetModifier(object source, DiverStatModifier modifier)
    {
        modifiers[source] = modifier;
        RecalculateOffsets();
    }

    /// <summary>移除指定来源的修正，其他来源继续生效。</summary>
    public void RemoveModifier(object source)
    {
        if (modifiers.Remove(source)) RecalculateOffsets();
    }

    private void RecalculateOffsets()
    {
        offsets = default;
        foreach (var modifier in modifiers.Values)
        {
            offsets.gasPerSecond += modifier.gasPerSecond;
            offsets.heartRate += modifier.heartRate;
            offsets.carbonPerSecond += modifier.carbonPerSecond;
            offsets.narcosisPerSecond += modifier.narcosisPerSecond;
        }
    }
}
