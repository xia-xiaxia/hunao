using UnityEngine;

public class StartButton : MonoBehaviour
{
    [Tooltip("把你要弹出的那个 Canvas 拖到这里")]
    [SerializeField] private GameObject canvasToShow; 

    public void OnStartButtonClick()
    {
        if (UIManager.Instance != null && canvasToShow != null)
        {
            // 呼叫 UIManager，打开 UI 并暂停游戏
            UIManager.Instance.OpenPauseUI(canvasToShow);
        }
    }
}