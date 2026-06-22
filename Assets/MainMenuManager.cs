using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;

public class MainMenuManager : MonoBehaviour
{
    [Header("Panels")]
    [SerializeField] GameObject mainPanel;       
    [SerializeField] GameObject creditsPanel;    

    [Header("Buttons - Main Panel")]
    [SerializeField] Button localPlayButton;
    [SerializeField] Button onlinePlayButton;
    [SerializeField] Button creditsButton;
    [SerializeField] Button quitButton;

    [Header("Buttons - Credits Panel")]
    [SerializeField] Button creditsBackButton;

    [Header("Scene Indices")]
    [SerializeField] int lobbySceneIndex = 1;   
    [SerializeField] int gameSceneIndex = 2;   

    [Header("Version Label (optional)")]
    [SerializeField] TextMeshProUGUI versionLabel;


    void Awake()
    {
        localPlayButton?.onClick.AddListener(OnLocalPlay);
        onlinePlayButton?.onClick.AddListener(OnOnlinePlay);
        creditsButton?.onClick.AddListener(OnShowCredits);
        quitButton?.onClick.AddListener(OnQuit);
        creditsBackButton?.onClick.AddListener(OnHideCredits);
    }

    void Start()
    {
        ShowPanel(mainPanel);

        if (versionLabel != null)
            versionLabel.text = $"v{Application.version}";

        Time.timeScale = 1f;
    }


    void OnLocalPlay()
    {
        GameModeData.SelectedMode = GameModeData.Mode.Local;
        SceneManager.LoadScene(gameSceneIndex);
    }

    void OnOnlinePlay()
    {
        GameModeData.SelectedMode = GameModeData.Mode.Online;
        SceneManager.LoadScene(lobbySceneIndex);
    }

    void OnShowCredits() => ShowPanel(creditsPanel);
    void OnHideCredits() => ShowPanel(mainPanel);

    void OnQuit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }


    void ShowPanel(GameObject target)
    {
        if (mainPanel != null) mainPanel.SetActive(target == mainPanel);
        if (creditsPanel != null) creditsPanel.SetActive(target == creditsPanel);
    }
}
