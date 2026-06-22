using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;
using Unity.Services.Core;
using Unity.Services.Authentication;
using Unity.Services.Lobbies;
using Unity.Services.Lobbies.Models;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.VectorGraphics;

public class OnlineLobbyManager : MonoBehaviour
{

    [Header("Scene Index")]
    [SerializeField] int gameSceneIndex = 3;
    [SerializeField] int mainMenuSceneIndex = 0;

    [Header("Lobby Config")]
    [SerializeField] int minPlayers = 2;
    [SerializeField] int maxPlayers = 4;

    [Header("Panels")]
    [SerializeField] GameObject mainLobbyPanel;  
    [SerializeField] GameObject waitingPanel;     
    [SerializeField] GameObject statusPanel;      

    [Header("Main Lobby Panel")]
    [SerializeField] Button createLobbyButton;
    [SerializeField] Button refreshListButton;
    [SerializeField] Button backButton;
    [SerializeField] Transform lobbyListContainer;
    [SerializeField] GameObject lobbyRowPrefab;    

    [Header("Waiting Panel")]
    [SerializeField] TextMeshProUGUI lobbyNameLabel;
    [SerializeField] TextMeshProUGUI playerCountLabel;
    [SerializeField] Transform playerListContainer;
    [SerializeField] GameObject playerRowPrefab;   
    [SerializeField] Button startGameButton;      
    [SerializeField] Button leaveLobbyButton;
    [SerializeField] TextMeshProUGUI startHintLabel;

    [Header("Status Panel")]
    [SerializeField] TextMeshProUGUI statusLabel;

    const string KEY_RELAY_CODE = "RelayCode";
    const string KEY_GAME_STARTED = "GameStarted";

    Lobby currentLobby;
    string localPlayerId;
    bool isHost;
    bool gameStarting;

    Coroutine heartbeatCoroutine;
    Coroutine pollCoroutine;

    async void Start()
    {
        SetStatus("Initialising services…");
        ShowPanel(statusPanel);

        createLobbyButton?.onClick.AddListener(OnCreateLobby);
        refreshListButton?.onClick.AddListener(() => _ = RefreshLobbyList());
        backButton?.onClick.AddListener(OnBack);
        startGameButton?.onClick.AddListener(OnStartGame);
        leaveLobbyButton?.onClick.AddListener(OnLeaveLobby);

        await InitialiseServices();
    }

    void OnDestroy()
    {
        StopAllCoroutines();
    }

    async Task InitialiseServices()
    {
        try
        {
            await UnityServices.InitializeAsync();

            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();

            localPlayerId = AuthenticationService.Instance.PlayerId;
            SetStatus($"Signed in as {localPlayerId[..6]}…");

            ShowPanel(mainLobbyPanel);

            if (!string.IsNullOrEmpty(GameModeData.PendingLobbyNotice))
            {
                SetStatus(GameModeData.PendingLobbyNotice);
                GameModeData.PendingLobbyNotice = "";
            }

            await RefreshLobbyList();
        }
        catch (Exception e)
        {
            SetStatus($"Initialisation failed:\n{e.Message}");
            ShowPanel(statusPanel);
        }
    }

    async void OnCreateLobby()
    {
        SetStatus("Creating lobby…");
        ShowPanel(statusPanel);

        try
        {
            string lobbyName = $"Room-{UnityEngine.Random.Range(1000, 9999)}";

            var options = new CreateLobbyOptions
            {
                IsPrivate = false,
                Data = new Dictionary<string, DataObject>
                {
                    { KEY_RELAY_CODE,   new DataObject(DataObject.VisibilityOptions.Member, "") },
                    { KEY_GAME_STARTED, new DataObject(DataObject.VisibilityOptions.Member, "false") }
                }
            };

            currentLobby = await LobbyService.Instance
                .CreateLobbyAsync(lobbyName, maxPlayers, options);

            isHost = true;
            GameModeData.MyOnlineSeat = 1;

            StartHeartbeat();
            StartPolling();

            ShowWaitingPanel();
        }
        catch (Exception e)
        {
            SetStatus($"Create failed:\n{e.Message}");
            ShowPanel(statusPanel);
            await Task.Delay(2000);
            ShowPanel(mainLobbyPanel);
        }
    }

    async void JoinLobby(string lobbyId)
    {
        SetStatus("Joining lobby…");
        ShowPanel(statusPanel);

        try
        {
            currentLobby = await LobbyService.Instance.JoinLobbyByIdAsync(lobbyId);
            isHost = false;
            StartPolling();
            ShowWaitingPanel();
        }
        catch (Exception e)
        {
            SetStatus($"Join failed:\n{e.Message}");
            ShowPanel(statusPanel);
            await Task.Delay(2000);
            ShowPanel(mainLobbyPanel);
        }
    }

    async void OnStartGame()
    {
        if (gameStarting) return;
        if (!isHost || currentLobby == null) return;
        if (currentLobby.Players.Count < minPlayers)
        {
            SetStatus($"Need at least {minPlayers} players.");
            return;
        }
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            return;

        gameStarting = true;

        SetStatus("Preparing network resources…");
        ShowPanel(statusPanel);

        try
        {
            Allocation allocation = await RelayService.Instance
                .CreateAllocationAsync(maxPlayers - 1);

            string joinCode = await RelayService.Instance
                .GetJoinCodeAsync(allocation.AllocationId);

            await LobbyService.Instance.UpdateLobbyAsync(currentLobby.Id,
                new UpdateLobbyOptions
                {
                    Data = new Dictionary<string, DataObject>
                    {
                        { KEY_RELAY_CODE,    new DataObject(DataObject.VisibilityOptions.Member, joinCode) },
                        { KEY_GAME_STARTED,  new DataObject(DataObject.VisibilityOptions.Member, "true") }
                    }
                });

            var transport = NetworkManager.Singleton
                .GetComponent<UnityTransport>();

            transport.SetHostRelayData(
                allocation.RelayServer.IpV4,
                (ushort)allocation.RelayServer.Port,
                allocation.AllocationIdBytes,
                allocation.Key,
                allocation.ConnectionData);


            GameModeData.SelectedMode = GameModeData.Mode.Online;
            GameModeData.PlayerCount = currentLobby.Players.Count;

            NetworkManager.Singleton.StartHost();
            string sceneName = System.IO.Path.GetFileNameWithoutExtension(SceneUtility.GetScenePathByBuildIndex(gameSceneIndex));
            NetworkManager.Singleton.SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
        }
        catch (Exception e)
        {
            gameStarting = false;
            SetStatus($"Start failed:\n{e.Message}");
            ShowPanel(statusPanel);
            await Task.Delay(2000);
            ShowWaitingPanel();
        }
    }

    async Task JoinRelay(string relayCode)
    {
        if (gameStarting) return;
        gameStarting = true;

        SetStatus("Establishing connection…");
        ShowPanel(statusPanel);

        try
        {
            JoinAllocation joinAlloc = await RelayService.Instance
                .JoinAllocationAsync(relayCode);

            var transport = NetworkManager.Singleton
                .GetComponent<UnityTransport>();

            transport.SetClientRelayData(
                joinAlloc.RelayServer.IpV4,
                (ushort)joinAlloc.RelayServer.Port,
                joinAlloc.AllocationIdBytes,
                joinAlloc.Key,
                joinAlloc.ConnectionData,
                joinAlloc.HostConnectionData);

            NetworkManager.Singleton.StartClient();
        }
        catch (Exception e)
        {
            SetStatus($"Relay join failed:\n{e.Message}");
            gameStarting = false;
            ShowPanel(statusPanel);
            await Task.Delay(2000);
            ShowWaitingPanel();
        }
    }

    async void OnLeaveLobby()
    {
        gameStarting = false;

        var lobbyToLeave = currentLobby;
        currentLobby = null;

        if (heartbeatCoroutine != null)
        {
            StopCoroutine(heartbeatCoroutine);
            heartbeatCoroutine = null;
        }

        if (pollCoroutine != null)
        {
            StopCoroutine(pollCoroutine);
            pollCoroutine = null;
        }

        StopAllCoroutines();

        try
        {
            if (lobbyToLeave != null)
            {
                if (isHost)
                    await LobbyService.Instance.DeleteLobbyAsync(lobbyToLeave.Id);
                else
                    await LobbyService.Instance.RemovePlayerAsync(lobbyToLeave.Id, localPlayerId);
            }
        }
        catch { }

        isHost = false;
        ShowPanel(mainLobbyPanel);
        await RefreshLobbyList();
    }

    void OnBack()
    {
        SceneManager.LoadScene(mainMenuSceneIndex);
    }

    async Task RefreshLobbyList()
    {
        try
        {
            var results = await LobbyService.Instance.QueryLobbiesAsync(
                new QueryLobbiesOptions { Count = 20 });

            // Clear old rows
            foreach (Transform child in lobbyListContainer)
                Destroy(child.gameObject);

            if (results.Results.Count == 0)
            {
                var empty = new GameObject("EmptyLabel");
                empty.transform.SetParent(lobbyListContainer, false);
                var txt = empty.AddComponent<TextMeshProUGUI>();
                txt.text = "No open lobbies found.";
                txt.fontSize = 18;
                return;
            }

            foreach (var lobby in results.Results)
            {
                if (lobby.AvailableSlots == 0) continue;

                var row = Instantiate(lobbyRowPrefab, lobbyListContainer);

                var lbl = row.GetComponentInChildren<TextMeshProUGUI>();
                if (lbl != null)
                    lbl.text =
                        $"{lobby.Name}   " +
                        $"[{lobby.Players.Count}/{lobby.MaxPlayers}]";

                var btn = row.GetComponentInChildren<Button>();
                if (btn != null)
                {
                    string id = lobby.Id; // capture for lambda
                    btn.onClick.AddListener(() => JoinLobby(id));
                }
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning($"Lobby list refresh failed: {e.Message}");
        }
    }

    void StartHeartbeat()
    {
        if (heartbeatCoroutine != null) StopCoroutine(heartbeatCoroutine);
        heartbeatCoroutine = StartCoroutine(HeartbeatCoroutine());
    }

    IEnumerator HeartbeatCoroutine()
    {
        var wait = new WaitForSecondsRealtime(15f);

        while (isHost && !gameStarting)
        {
            if (currentLobby == null)
                yield break;

            string lobbyId = currentLobby.Id;

            yield return wait;

            if (!isHost || gameStarting || currentLobby == null)
                yield break;

            _ = LobbyService.Instance.SendHeartbeatPingAsync(lobbyId);
        }
    }

    void StartPolling()
    {
        if (pollCoroutine != null) StopCoroutine(pollCoroutine);
        pollCoroutine = StartCoroutine(PollCoroutine());
    }

    IEnumerator PollCoroutine()
    {
        var wait = new WaitForSecondsRealtime(2f);

        while (currentLobby != null && !gameStarting)
        {
            yield return wait;

            Task<Lobby> fetchTask;

            try
            {
                fetchTask =
                    LobbyService.Instance.GetLobbyAsync(currentLobby.Id);
            }
            catch
            {
                yield break;
            }

            yield return new WaitUntil(() => fetchTask.IsCompleted);

            if (fetchTask.IsFaulted)
            {
                Debug.Log("Player was removed from lobby.");

                GameModeData.PendingLobbyNotice =
                    "You were removed from the lobby by the host.";

                currentLobby = null;

                ShowPanel(mainLobbyPanel);
                _ = RefreshLobbyList();

                yield break;
            }

            currentLobby = fetchTask.Result;
            RefreshWaitingPanel();
            bool stillInLobby = false;
            foreach (var p in currentLobby.Players)
            {
                if (p.Id == localPlayerId)
                {
                    stillInLobby = true;
                    break;
                }
            }

            if (!stillInLobby)
            {
                GameModeData.PendingLobbyNotice = "You were removed from the lobby by the host.";

                currentLobby = null;
                isHost = false;
                gameStarting = false;

                StopAllCoroutines();
                ShowPanel(mainLobbyPanel);
                _ = RefreshLobbyList();

                yield break;
            }

            if (!isHost
                && currentLobby.Data != null
                && currentLobby.Data.TryGetValue(KEY_GAME_STARTED, out var started)
                && started.Value == "true"
                && currentLobby.Data.TryGetValue(KEY_RELAY_CODE, out var code)
                && !string.IsNullOrEmpty(code.Value))
            {
                GameModeData.SelectedMode = GameModeData.Mode.Online;
                GameModeData.PlayerCount = currentLobby.Players.Count;

                _ = JoinRelay(code.Value);
                yield break;
            }
        }
    }

    void ShowWaitingPanel()
    {
        ShowPanel(waitingPanel);
        RefreshWaitingPanel();
    }

    void RefreshWaitingPanel()
    {
        int playerCount = currentLobby != null ? currentLobby.Players.Count : 0;

        if (startHintLabel != null)
        {
            startHintLabel.gameObject.SetActive(true);

            if (gameStarting)
                startHintLabel.text = "Starting game...";
            else
                startHintLabel.text = playerCount < minPlayers
                    ? $"Waiting for players"
                    : $"Ready to start";
        }

        if (lobbyNameLabel != null && currentLobby != null)
            lobbyNameLabel.text = currentLobby.Name;

        if (playerCountLabel != null && currentLobby != null)
            playerCountLabel.text = $"{currentLobby.Players.Count} / {currentLobby.MaxPlayers} players";

        if (startGameButton != null)
        {
            startGameButton.gameObject.SetActive(isHost);
            startGameButton.interactable = isHost && playerCount >= minPlayers;
        }

        if (playerListContainer != null && currentLobby != null)
        {
            foreach (Transform c in playerListContainer) Destroy(c.gameObject);

            int seat = 1;
            foreach (var p in currentLobby.Players)
            {
                var row = Instantiate(playerRowPrefab, playerListContainer);

                var lbl = row.GetComponentInChildren<TextMeshProUGUI>();
                if (lbl != null)
                    lbl.text = p.Id == localPlayerId ? $"Player {seat} (You)" : $"Player {seat}";

                var kickButton = row.transform.Find("KickButton")?.GetComponent<Button>();
                if (kickButton != null)
                {
                    bool canKick = isHost && p.Id != currentLobby.HostId;
                    kickButton.gameObject.SetActive(canKick);

                    string targetId = p.Id;
                    kickButton.onClick.RemoveAllListeners();
                    kickButton.onClick.AddListener(() => _ = KickPlayer(targetId));
                }

                seat++;
            }
        }
    }

    void SetStatus(string msg)
    {
        if (statusLabel != null) statusLabel.text = msg;
    }

    void ShowPanel(GameObject target)
    {
        if (mainLobbyPanel != null) mainLobbyPanel.SetActive(target == mainLobbyPanel);
        if (waitingPanel != null) waitingPanel.SetActive(target == waitingPanel);
        if (statusPanel != null) statusPanel.SetActive(target == statusPanel);
    }

    async Task KickPlayer(string playerId)
    {
        if (!isHost || currentLobby == null) return;

        try
        {
            await LobbyService.Instance.RemovePlayerAsync(currentLobby.Id, playerId);
            SetStatus("Player removed from lobby.");
            currentLobby = await LobbyService.Instance.GetLobbyAsync(currentLobby.Id);
            RefreshWaitingPanel();
        }
        catch (Exception e)
        {
            SetStatus($"Kick failed: {e.Message}");
        }
    }


}