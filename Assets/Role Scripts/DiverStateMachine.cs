using System;
using UnityEngine;

/// <summary>每名潜水员独立的运动状态机。移动组件提交意图，属性和表现组件读取结果。</summary>
[DisallowMultipleComponent]
public sealed class DiverStateMachine : MonoBehaviour
{
    public DiverMotion Current { get; private set; } = DiverMotion.Idle;

    /// <summary>转换完成后触发一次，依次传出退出的状态和进入的状态。</summary>
    public event Action<DiverMotion, DiverMotion> StateChanged;

    public void UpdateLocomotion(bool moving, bool sprintHeld)
    {
        if (!moving)
            TryTransition(DiverMotion.Idle);
        else
            TryTransition(sprintHeld ? DiverMotion.Sprinting : DiverMotion.Swimming);
    }

    /// <summary>供死亡判定调用。死亡是本次角色实例的终态。</summary>
    public void Die() => TryTransition(DiverMotion.Dead);

    internal bool TryTransition(DiverMotion next)
    {
        if (Current == DiverMotion.Dead || next == Current) return false;
        switch (next)
        {
            case DiverMotion.Idle:
            case DiverMotion.Swimming:
            case DiverMotion.Sprinting:
            case DiverMotion.Dead:
                var previous = Current;
                Current = next;
                StateChanged?.Invoke(previous, next);
                return true;
            default:
                throw new ArgumentOutOfRangeException(nameof(next), next, "未知的潜水员状态");
        }
    }
}

#if UNITY_EDITOR
[UnityEditor.CustomEditor(typeof(DiverStateMachine))]
internal sealed class DiverStateMachineEditor : UnityEditor.Editor
{
    public override void OnInspectorGUI()
    {
        using (new UnityEditor.EditorGUI.DisabledScope(true))
            UnityEditor.EditorGUILayout.EnumPopup("当前角色状态", ((DiverStateMachine)target).Current);
    }

    public override bool RequiresConstantRepaint() => Application.isPlaying;
}
#endif
