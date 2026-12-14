using UnityEngine;

public class UIManager : MonoBehaviour
{
    // 单例模式，方便其他脚本随时调用它
    public static UIManager Instance { get; private set; }

    private void Awake()
    {
        // 确保场景中只有一个 UIManager
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
        }
        else
        {
            Instance = this;
        }
    }

    /// <summary>
    /// 打开 UI，并暂停游戏
    /// </summary>
    public void OpenPauseUI(GameObject canvasToShow)
    {
        if (canvasToShow != null)
        {
            canvasToShow.SetActive(true); // 显示 Canvas
            Time.timeScale = 0f;          // 冻结时间（背景暂停）
        }
    }

    /// <summary>
    /// 关闭 UI，并恢复游戏
    /// </summary>
    public void ClosePauseUI(GameObject canvasToHide)
    {
        if (canvasToHide != null)
        {
            canvasToHide.SetActive(false); // 隐藏 Canvas
            Time.timeScale = 1f;           // 恢复时间
        }
    }
}