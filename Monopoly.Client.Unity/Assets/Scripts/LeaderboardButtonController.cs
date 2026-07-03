using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class LeaderboardButtonController : MonoBehaviour
{
    [SerializeField] private Button btnLeaderboard;
    [SerializeField] private TMP_Text txtButtonLabel;

    private bool isRequesting;

    private void Start()
    {
        if (btnLeaderboard != null)
            btnLeaderboard.onClick.AddListener(OnLeaderboardClicked);
    }

    private void OnDestroy()
    {
        if (btnLeaderboard != null)
            btnLeaderboard.onClick.RemoveListener(OnLeaderboardClicked);
    }

    private void OnLeaderboardClicked()
    {
        if (NetworkManager.Instance == null)
        {
            Debug.LogWarning("[LeaderboardButtonController] NetworkManager is null.");
            return;
        }

        if (isRequesting)
            return;

        isRequesting = true;

        if (btnLeaderboard != null)
            btnLeaderboard.interactable = false;

        if (txtButtonLabel != null)
            txtButtonLabel.text = "Đang tải...";

        GameOverUI.EnsureExists();
        NetworkManager.Instance.RequestLeaderboard();

        Invoke(nameof(ResetButtonState), 1.5f);
    }

    private void ResetButtonState()
    {
        isRequesting = false;

        if (btnLeaderboard != null)
            btnLeaderboard.interactable = true;

        if (txtButtonLabel != null)
            txtButtonLabel.text = "BXH";
    }
}