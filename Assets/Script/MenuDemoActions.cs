using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// 仅用于演示场景的点击行为。
/// 实际项目里请把 MenuItem 的 On Click 换成你自己的场景加载、设置面板、退出逻辑。
/// </summary>
public class MenuDemoActions : MonoBehaviour
{
    public void StartGame()
    {
        Debug.Log("[MenuDemo] 开始游戏（实际项目里替换成加载场景）");
    }

    public void OpenSettings()
    {
        Debug.Log("[MenuDemo] 打开设置（实际项目里替换成打开设置面板）");
    }

    public void QuitGame()
    {
        Debug.Log("[MenuDemo] 退出游戏");
#if UNITY_EDITOR
        EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
