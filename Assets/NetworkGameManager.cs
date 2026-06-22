using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;
using Unity.Netcode;
using UnityEngine.UI;

public class NetworkGameManager : NetworkBehaviour
{

    [Header("Board (online scene uses CircleBoard)")]
    public CircleBoard circleBoard;

    [Header("Scene Setup (assign OnlineSceneSetup component)")]
    public OnlineSceneSetup onlineSceneSetup;

    [Header("Magnet Prefab")]
    public GameObject magnetPrefab;

    [Header("Board Renderer")]
    public MeshRenderer boardRenderer;
    public Material[] seatMaterials;

    [Header("Global UI — visible to all clients")]
    [SerializeField] private GameObject loadingPanel;
    [SerializeField] private TextMeshProUGUI waitingLabel;
    public TextMeshProUGUI turnLabel;
    [SerializeField] private GameObject postGamePanel;
    [SerializeField] private TMPro.TextMeshProUGUI postGameLabel;
    [SerializeField] private int lobbySceneIndex = 1;
    [SerializeField] private Button restartButton;

    [Header("Per-Seat Inventory Racks (seat 1 = index 0 …)")]
    public InventoryRack[] racks;     

    [Header("Local Inventory UI")]
    [SerializeField] private InventoryUI localInventoryUI;

    [Header("Per-Seat Timer Labels")]
    public TextMeshProUGUI[] timerLabels;

    [Header("Player Info Strip (one panel + label per seat)")]
    [SerializeField] private TextMeshPro[] boardCountLabels;
    public GameObject[] playerInfoPanels;
    public TextMeshProUGUI[] playerInfoLabels;

    [Header("Rules")]
    public int startingMagnets = 10;
    public float turnDuration = 30f;
    public float settleDelay = 1.5f;
    public bool seat1NorthUp = true;    

    [Header("Audio")]
    public AudioClip placeSound;
    public AudioClip collideSound;

    readonly NetworkVariable<int> currentTurnSeatIndex = new(0,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);

    readonly NetworkVariable<bool> isSimulating = new(false,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);

    readonly NetworkVariable<bool> gameOver = new(false,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);

    readonly NetworkVariable<float> networkTimeLeft = new(0f,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);

    readonly Dictionary<ulong, int> clientSeatMap = new();
    readonly List<ulong> connectedClients = new();

    int[] seatRackCounts;
    List<MagnetPiece>[] onBoard;
    int lastPlacedSeat;
    bool timerRunning;
    bool collisionOccurred;
    bool anyCollisionThisTurn;
    bool turnSwitchQueued;
    readonly HashSet<long> processedCollisionPairs = new();
    Coroutine settleRoutine;
    bool gameStarted = false;
    int activePlayerCount;
    Material[] cachedBoardMaterials;
    int lastBoardSeat = -1;

    int mySeat = -1;  

    AudioSource audioSource;
    [SerializeField] private AudioSource musicSource;
    [SerializeField] private Button musicToggleButton;
    [SerializeField] private TextMeshProUGUI musicToggleLabel;
    private bool musicMuted;

    readonly NetworkVariable<bool> disconnectGraceActive = new(
    false,
    NetworkVariableReadPermission.Everyone,
    NetworkVariableWritePermission.Server);

    readonly NetworkVariable<float> disconnectGraceTimeLeft = new(
        0f,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);

    [SerializeField] private GameObject disconnectPanel;
    [SerializeField] private TextMeshProUGUI disconnectMessageLabel;
    [SerializeField] private Button lobbyButton;
    [SerializeField] private float disconnectGraceSeconds = 10f;
    [SerializeField] private TMPro.TextMeshProUGUI disconnectLabel;
    bool sessionClosing;
    public int CurrentSeat => currentTurnSeatIndex.Value + 1;
    public bool IsSimulatingNow => isSimulating.Value;
    public bool IsMyTurn => mySeat > 0 && mySeat == CurrentSeat;

    bool matchInitialized = false;
    void Awake()
    {
        if (loadingPanel != null)
            loadingPanel.SetActive(true);
        if (waitingLabel != null)
            waitingLabel.gameObject.SetActive(false);
        RefreshWaitingLabel();
        audioSource = GetComponent<AudioSource>();
        disconnectPanel?.SetActive(false);
        restartButton?.onClick.AddListener(RestartGame);
        lobbyButton?.onClick.AddListener(BackToLobby);
        musicToggleButton?.onClick.AddListener(ToggleMusic);
        disconnectPanel?.SetActive(false);
        UpdateMusicButton();
        if (boardRenderer != null)
            cachedBoardMaterials = boardRenderer.materials;
        if (postGamePanel != null)
            postGamePanel.SetActive(false);
        if (restartButton != null)
            restartButton.gameObject.SetActive(false);
        if (localInventoryUI != null)
            localInventoryUI.gameObject.SetActive(false);
        Time.timeScale = 1f;
    }
    [ClientRpc]
    void HideLoadingPanelClientRpc()
    {
        if (loadingPanel != null)
            loadingPanel.SetActive(false);
    }

    [ClientRpc]
    void ShowDisconnectPanelClientRpc(string message, float seconds)
    {
        if (disconnectPanel != null)
            disconnectPanel.SetActive(true);

        if (disconnectMessageLabel != null)
            disconnectMessageLabel.text = $"{message}\nReturning to lobby in {seconds:0} seconds.";
    }
    void BeginDisconnectGrace(string message)
    {
        if (sessionClosing) return;

        sessionClosing = true;
        timerRunning = false;
        isSimulating.Value = false;

        GameModeData.PendingLobbyNotice = message;

        disconnectGraceTimeLeft.Value = disconnectGraceSeconds;
        disconnectGraceActive.Value = true;

        ShowDisconnectPanelClientRpc(message, disconnectGraceSeconds);
    }
    void ToggleMusic()
    {
        musicMuted = !musicMuted;

        if (musicSource != null)
            musicSource.mute = musicMuted;

        UpdateMusicButton();
    }

    void UpdateMusicButton()
    {
        if (musicToggleLabel != null)
            musicToggleLabel.text = musicMuted ? "Music: Off" : "Music: On";
    }
    public override void OnNetworkSpawn()
    {
        if (postGamePanel != null)
            postGamePanel.SetActive(false);

        if (loadingPanel != null)
            loadingPanel.SetActive(true);

        if (IsServer)
        {
            connectedClients.Clear();
            clientSeatMap.Clear();

            gameStarted = false;
            matchInitialized = false;
            sessionClosing = false;

            foreach (var id in NetworkManager.Singleton.ConnectedClientsIds)
                AssignSeat(id);

            int expectedPlayers = GameModeData.PlayerCount;

            if (NetworkManager.Singleton.ConnectedClientsIds.Count >= expectedPlayers && !gameStarted)
            {
                gameStarted = true;
                StartCoroutine(BeginMatchAfterDelay());
            }
        }

        base.OnNetworkSpawn();

        currentTurnSeatIndex.OnValueChanged += (_, _) => UpdateUI();
        isSimulating.OnValueChanged += (_, _) => UpdateUI();
        gameOver.OnValueChanged += (_, next) =>
        {
            if (next) UpdateUI();
        };

        if (!IsServer) return;
        if (matchInitialized) return;

        NetworkManager.Singleton.OnClientConnectedCallback += OnClientConnected;
        NetworkManager.Singleton.OnClientDisconnectCallback += OnClientDisconnected;

        StartCoroutine(AssignInitialSeatsNextFrame());
    }
    IEnumerator AssignInitialSeatsNextFrame()
    {
        yield return null;

        if (!IsServer) yield break;

        foreach (var id in NetworkManager.Singleton.ConnectedClientsIds)
            AssignSeat(id);

        RefreshWaitingLabel();
    }
    public override void OnDestroy()
    {
        base.OnDestroy();
    }

    public override void OnNetworkDespawn()
    {
        base.OnNetworkDespawn();
        if (!IsServer) return;
        NetworkManager.Singleton.OnClientConnectedCallback -= OnClientConnected;
        NetworkManager.Singleton.OnClientDisconnectCallback -= OnClientDisconnected;
    }

    void AssignSeat(ulong clientId)
    {
        Debug.Log($"AssignSeat -> {clientId}");

        if (clientSeatMap.ContainsKey(clientId))
        {
            Debug.Log($"AssignSeat skipped, already assigned: {clientId}");
            return;
        }

        int seat = connectedClients.Count + 1;
        Debug.Log($"Client {clientId} assigned seat {seat}");

        clientSeatMap[clientId] = seat;
        connectedClients.Add(clientId);

        ReceiveSeatClientRpc(seat, new ClientRpcParams
        {
            Send = new ClientRpcSendParams
            {
                TargetClientIds = new[] { clientId }
            }
        });
    }

    [ClientRpc]
    void ApplySeatCameraClientRpc(
    int seat,
    int playerCount,
    ClientRpcParams rpcParams = default)
    {
        if (onlineSceneSetup != null)
            onlineSceneSetup.SetupLocalCamera(seat, playerCount);
    }

    [ClientRpc]
    void ReceiveSeatClientRpc(int seat, ClientRpcParams _ = default)
    {
        mySeat = seat;
        GameModeData.MyOnlineSeat = seat;

        SetupLocalUI(seat);
        UpdateUI();
    }


    void OnClientConnected(ulong clientId)
    {
        AssignSeat(clientId);

        RefreshWaitingLabel();

        if (gameStarted)
            return;

        int expectedPlayers = GameModeData.PlayerCount;

        if (connectedClients.Count < expectedPlayers)
        {
            Debug.Log($"Waiting players... {connectedClients.Count}/{expectedPlayers}");
            return;
        }

        if (!gameStarted)
        {
            gameStarted = true;
            StartCoroutine(BeginMatchAfterDelay());
        }
    }

    IEnumerator BeginMatchAfterDelay()
    {
        if (connectedClients.Count < 2 || connectedClients.Count > 4)
            yield break;
        if (matchInitialized)
            yield break;

        yield return new WaitForSeconds(1f);

        int n = connectedClients.Count;
        activePlayerCount = connectedClients.Count;
        seatRackCounts = new int[n];
        onBoard = new List<MagnetPiece>[n];

        for (int i = 0; i < n; i++)
        {
            seatRackCounts[i] = startingMagnets;
            onBoard[i] = new List<MagnetPiece>();
        }

        onlineSceneSetup?.ApplyLayout(n);
        ApplyLayoutClientRpc(n);

        foreach (var kvp in clientSeatMap)
        {
            ulong clientId = kvp.Key;
            int seat = kvp.Value;

            ApplySeatCameraClientRpc(seat, n, new ClientRpcParams
            {
                Send = new ClientRpcSendParams { TargetClientIds = new[] { clientId } }
            });
        }

        SpawnMagnets();
        matchInitialized = true;
        SyncCountsClientRpc(GetCurrentCounts());

        HideLoadingPanelClientRpc();

        StartTurnServer();
    }

    void OnClientDisconnected(ulong id)
    {
        if (!clientSeatMap.TryGetValue(id, out int seat)) return;

        clientSeatMap.Remove(id);
        connectedClients.Remove(id);

        if (connectedClients.Count == 0)
        {
            DeclareDrawServer("All players disconnected.");
            return;
        }

        if (matchInitialized && !gameOver.Value && !sessionClosing)
            BeginDisconnectGrace($"Player {seat} oyundan ayrýldý");

        RefreshWaitingLabel();
        currentTurnSeatIndex.Value = currentTurnSeatIndex.Value % connectedClients.Count;
    }

    public bool TryPlaceMagnet(MagnetPiece piece, Vector3 worldPos)
    {
        if (piece == null) return false;
        if (isSimulating.Value || gameOver.Value) return false;

        var netObj = piece.GetComponent<NetworkObject>();
        if (netObj == null) return false;

        RequestPlaceMagnetServerRpc(
            new NetworkObjectReference(netObj),
            worldPos
        );

        return true;
    }

    void SpawnMagnets()
    {
        if (magnetPrefab == null)
        {
            return;
        }

        if (racks == null)
        {
            return;
        }

        for (int s = 0; s < connectedClients.Count && s < racks.Length; s++)
        {
            var rack = racks[s];
            if (rack == null)
            {
                continue;
            }

            for (int m = 0; m < startingMagnets; m++)
            {
                var go = Instantiate(magnetPrefab);

                if (!go.TryGetComponent(out MagnetPiece piece))
                {
                    Destroy(go);
                    continue;
                }

                if (!go.TryGetComponent(out NetworkObject netObj))
                {
                    Destroy(go);
                    continue;
                }

                netObj.Spawn(true);

                if (rack.TryPlacePieceInFirstFreeSlot(piece, s + 1, out int slotIndex))
                {
                    SyncInitialPieceClientRpc(
                        new NetworkObjectReference(netObj),
                        s,
                        slotIndex,
                        s + 1
                    );
                }
            }
        }
    }


    void StartTurnServer()
    {
        Debug.Log($"StartTurnServer -> CurrentSeat={CurrentSeat}, hostSeat={mySeat}, activePlayers={connectedClients.Count}");
        if (seatRackCounts == null || seatRackCounts.Length < 2 || connectedClients.Count < 2)
            return;
        if (!matchInitialized)
            return;

        processedCollisionPairs.Clear();
        turnSwitchQueued = false;
        anyCollisionThisTurn = false;
        collisionOccurred = false;

        int emptyCount = 0;
        int lastEmpty = -1;

        for (int i = 0; i < activePlayerCount; i++)
        {
            if (seatRackCounts[i] <= 0)
            {
                emptyCount++;
                lastEmpty = i;
            }
        }

        if (emptyCount == 1)
        {
            DeclareWinnerServer(lastEmpty + 1, "finished all magnets first!");
            return;
        }

        networkTimeLeft.Value = turnDuration;
        timerRunning = true;
        isSimulating.Value = false;
    }

    void Update()
    {
        if (disconnectGraceActive.Value)
        {
            if (IsServer)
            {
                disconnectGraceTimeLeft.Value -= Time.unscaledDeltaTime;
                if (disconnectGraceTimeLeft.Value <= 0f)
                {
                    disconnectGraceActive.Value = false;
                    EndSessionAfterDisconnect();
                }
            }

            if (disconnectMessageLabel != null)
            {
                int sec = Mathf.CeilToInt(Mathf.Max(disconnectGraceTimeLeft.Value, 0f));
                disconnectMessageLabel.text = $"A player left. Returning to lobby in {sec} seconds.";
            }

            return;
        }
        if (!isSimulating.Value && !gameOver.Value && networkTimeLeft.Value > 0f)
        {
            int seatIdx = currentTurnSeatIndex.Value;
            float t = networkTimeLeft.Value;

            for (int i = 0; i < timerLabels.Length; i++)
            {
                if (timerLabels[i] == null) continue;
                timerLabels[i].text = i == seatIdx
                    ? Mathf.CeilToInt(Mathf.Max(t, 0f)).ToString() : "";
                timerLabels[i].color = t <= 3f ? Color.red : Color.white;
            }
        }

        if (!IsServer || !timerRunning || gameOver.Value) return;
        networkTimeLeft.Value -= Time.deltaTime;
        if (networkTimeLeft.Value <= 0f)
        {
            timerRunning = false;
            AdvanceTurnServer();
        }
    }

    void AdvanceTurnServer()
    {
        if (connectedClients.Count == 0) return;
        currentTurnSeatIndex.Value =
            (currentTurnSeatIndex.Value + 1) % connectedClients.Count;
        StartTurnServer();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void RequestPlaceMagnetServerRpc(
    NetworkObjectReference pieceRef,
    Vector3 worldPos,
    RpcParams rpcParams = default)
    {
        ulong senderId = rpcParams.Receive.SenderClientId;

        if (isSimulating.Value) return;
        if (!timerRunning) return;
        if (!clientSeatMap.TryGetValue(senderId, out int seat)) return;
        if (seat != CurrentSeat) return;
        if (circleBoard == null || !circleBoard.IsInsideCircle(worldPos)) return;

        int seatIdx = seat - 1;
        if (seatIdx >= racks.Length) return;

        var rack = racks[seatIdx];
        if (rack == null) return;

        pieceRef.TryGet(out var netObj);
        var piece = netObj.GetComponent<MagnetPiece>();
        if (piece == null) return;

        var mf = piece.GetComponent<MagneticForce>();
        bool northUp = (seat % 2) == 1; 
        piece.SetNorthPoleUp(northUp);

        Vector3 boardPos = new Vector3(worldPos.x, 0.15f, worldPos.z);

        rack.RemoveFromRack(piece);

        piece.ApplyBoardState(boardPos, Quaternion.identity);

        var collision = piece.GetComponent<MagnetCollision>();
        if (collision != null)
            collision.enabled = true;

        var magnetic = piece.GetComponent<MagneticForce>();
        if (magnetic != null)
        {
            magnetic.enabled = true;
            magnetic.SetBoardActive(true);
        }

        SetPieceBoardStateClientRpc(
            new NetworkObjectReference(netObj),
            seatIdx,
            boardPos,
            Quaternion.identity,
            northUp
        );

        seatRackCounts[seatIdx] = rack.Count;
        SyncCountsClientRpc(GetCurrentCounts());
        RefreshInventoryClientRpc();

        if (CheckImmediateWinner())
            return;

        lastPlacedSeat = seat;
        timerRunning = false;
        isSimulating.Value = true;

        SyncCountsClientRpc(GetCurrentCounts());
        PlaySoundClientRpc(SoundType.Place);

        if (settleRoutine != null) StopCoroutine(settleRoutine);
        settleRoutine = StartCoroutine(ResolveAfterPlacement());
    }

    [ClientRpc]
    void RefreshInventoryClientRpc()
    {
        if (mySeat <= 0) return;

        int myIdx = mySeat - 1;

        if (localInventoryUI != null &&
            myIdx >= 0 &&
            myIdx < racks.Length)
        {
            localInventoryUI.Rebuild(racks[myIdx]);
        }
    }
    bool CheckImmediateWinner()
    {
        for (int i = 0; i < activePlayerCount; i++)
        {
            if (seatRackCounts[i] <= 0)
            {
                DeclareWinnerServer(i + 1, "finished all magnets first!");
                return true;
            }
        }
        return false;
    }

    IEnumerator ResolveAfterPlacement()
    {
        yield return new WaitForSecondsRealtime(settleDelay);

        if (gameOver.Value)
            yield break;

        if (anyCollisionThisTurn)
            yield break;

        CheckOutOfBoundsServer();

        if (gameOver.Value)
            yield break;

        isSimulating.Value = false;
        AdvanceTurnServer();
    }

    public void OnMagnetsCollideServer(MagnetPiece a, MagnetPiece b)
    {
        if (!IsServer) return;
        if (a == null || b == null || a == b) return;

        long key = PairKey(a, b);
        if (processedCollisionPairs.Contains(key)) return;
        processedCollisionPairs.Add(key);
        anyCollisionThisTurn = true;

        PlaySoundClientRpc(SoundType.Collide);

        if (settleRoutine != null) { StopCoroutine(settleRoutine); settleRoutine = null; }

        if (!collisionOccurred)
        {
            collisionOccurred = true;
            isSimulating.Value = false;
            timerRunning = false;
        }

        int receiverIdx = lastPlacedSeat - 1;
        ReturnToRackServer(a, receiverIdx);
        ReturnToRackServer(b, receiverIdx);

        SyncCountsClientRpc(GetCurrentCounts());

        if (!turnSwitchQueued)
        {
            turnSwitchQueued = true;
            StartCoroutine(PauseThenAdvance(1f));
        }
    }

    IEnumerator PauseThenAdvance(float delay)
    {
        yield return new WaitForSeconds(delay);
        AdvanceTurnServer();
    }

    [ClientRpc]
    void ApplyLayoutClientRpc(int playerCount)
    {
        onlineSceneSetup?.ApplyLayout(playerCount);
    }
    void ReturnToRackServer(MagnetPiece piece, int seatIdx)
    {
        if (piece == null) return;
        if (seatIdx < 0 || seatIdx >= racks.Length) return;

        foreach (var list in onBoard)
            list.Remove(piece);

        var rack = racks[seatIdx];
        if (rack == null) return;

        int slotIndex = rack.GetFreeSlotIndexPublic();
        if (slotIndex < 0) return;

        rack.ForcePlacePiece(piece, slotIndex, seatIdx + 1);

        piece.ApplyInventoryState(
            seatIdx + 1,
            rack.slots[slotIndex]
        );

        seatRackCounts[seatIdx] = rack.Count;

        bool northUp = piece.Owner == 1 || piece.Owner == 3;

        SetPieceInventoryStateClientRpc(
            new NetworkObjectReference(piece.GetComponent<NetworkObject>()),
            seatIdx,
            slotIndex,
            seatIdx + 1,
            northUp
        );
    }

    void CheckOutOfBoundsServer()
    {
        for (int s = 0; s < onBoard.Length; s++)
        {
            var list = onBoard[s];

            for (int i = list.Count - 1; i >= 0; i--)
            {
                var p = list[i];

                if (p == null || p.IsInInventory)
                    continue;

                if (circleBoard != null &&
                    circleBoard.IsInsideCircle(p.transform.position))
                    continue;

                ReturnToRackServer(p, lastPlacedSeat - 1);
            }
        }
        SyncCountsClientRpc(GetCurrentCounts());
    }


    void DeclareWinnerServer(int winningSeat, string reason)
    {
        timerRunning = false; isSimulating.Value = false; gameOver.Value = true;
        if (settleRoutine != null) StopCoroutine(settleRoutine);
        ShowResultClientRpc($"Player {winningSeat} wins!\nPlayer {winningSeat} {reason}");
    }

    void DeclareDrawServer(string reason)
    {
        timerRunning = false; isSimulating.Value = false; gameOver.Value = true;
        if (settleRoutine != null) StopCoroutine(settleRoutine);
        ShowResultClientRpc($"Draw!\n{reason}");
    }


    [ClientRpc]
    void SyncInitialPieceClientRpc(NetworkObjectReference pieceRef, int seatIdx, int slotIdx, int owner)
    {
        if (seatIdx < 0 || seatIdx >= racks.Length) return;
        if (!pieceRef.TryGet(out var netObj)) return;

        var piece = netObj.GetComponent<MagnetPiece>();
        if (piece == null) return;

        var rack = racks[seatIdx];
        if (rack == null) return;

        rack.RegisterPieceOnly(piece, slotIdx);
        piece.ApplyInventoryState(owner, rack.slots[slotIdx]);

        if (mySeat > 0 && localInventoryUI != null && mySeat - 1 < racks.Length)
            localInventoryUI.Rebuild(racks[mySeat - 1]);
    }

    [ClientRpc]
    void SyncCountsClientRpc(int[] counts)
    {
        seatRackCounts = counts;
        UpdateBoardCountLabels();
        UpdateUI();
    }
    void UpdateBoardCountLabels()
    {
        if (boardCountLabels == null || seatRackCounts == null) return;

        for (int i = 0; i < boardCountLabels.Length && i < seatRackCounts.Length; i++)
        {
            if (boardCountLabels[i] == null) continue;
            boardCountLabels[i].text = $"{seatRackCounts[i]}";
        }
    }
    enum SoundType { Place, Collide }

    [ClientRpc]
    void PlaySoundClientRpc(SoundType type)
    {
        if (audioSource == null) return;
        var clip = type == SoundType.Place ? placeSound : collideSound;
        if (clip != null) audioSource.PlayOneShot(clip);
    }

    [ClientRpc]
    void ShowResultClientRpc(string msg)
    {
        if (postGamePanel != null)
            postGamePanel.SetActive(true);

        if (postGameLabel != null)
            postGameLabel.text = msg;

        if (restartButton != null)
        {
            restartButton.gameObject.SetActive(true);
            restartButton.interactable = IsServer;
        }

        if (lobbyButton != null)
        {
            lobbyButton.gameObject.SetActive(true);
            lobbyButton.interactable = true;
        }

        if (waitingLabel != null)
            waitingLabel.gameObject.SetActive(false);

        Time.timeScale = 0f;
    }
    public void BackToLobby()
    {
        Time.timeScale = 1f;

        if (IsServer)
        {
            DoBackToMainMenu();
        }
        else
        {
            NetworkManager.Singleton?.Shutdown();
            SceneManager.LoadScene(lobbySceneIndex);
        }
    }

    [ClientRpc]
    void SetPieceInventoryStateClientRpc(
    NetworkObjectReference pieceRef,
    int seatIdx,
    int slotIdx,
    int owner,
    bool northUp)
    {
        if (!pieceRef.TryGet(out var netObj))
            return;
        if (seatIdx < 0 || seatIdx >= racks.Length)
            return;

        var piece = netObj.GetComponent<MagnetPiece>();
        if (piece == null)
            return;

        piece.SetNorthPoleUp(northUp);

        var rack = racks[seatIdx];
        rack.RegisterPieceOnly(piece, slotIdx);

        if (rack != null)
            piece.ApplyInventoryState(owner, rack.slots[slotIdx]);
    }

    [ClientRpc]
    void SetPieceBoardStateClientRpc(
    NetworkObjectReference pieceRef,
    int seatIdx,
    Vector3 pos,
    Quaternion rot,
    bool northUp)
    {
        if (!pieceRef.TryGet(out var netObj))
            return;

        var piece = netObj.GetComponent<MagnetPiece>();
        if (piece == null)
            return;

        piece.SetNorthPoleUp(northUp);

        if (seatIdx >= 0 && seatIdx < racks.Length)
            racks[seatIdx]?.ForceRemovePiece(piece);

        if (piece != null)
        {
            var rb = piece.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.isKinematic = false;
                rb.detectCollisions = true;
            }
        }

        piece.ApplyBoardState(pos, rot);
    }

    void DoBackToMainMenu()
    {
        Time.timeScale = 1f;

        if (NetworkManager.Singleton != null)
            NetworkManager.Singleton.Shutdown();

        SceneManager.LoadScene(lobbySceneIndex);
    }

    [ClientRpc]
    void SetWaitingLabelClientRpc(bool visible, string text)
    {
        if (waitingLabel == null) return;

        waitingLabel.gameObject.SetActive(visible);
        if (visible)
            waitingLabel.text = text;
    }
    void SetupLocalUI(int seat)
    {
        if (localInventoryUI == null) return;
        if (racks == null || seat - 1 < 0 || seat - 1 >= racks.Length || racks[seat - 1] == null) return;

        localInventoryUI.gameObject.SetActive(true);
        localInventoryUI.Initialize(racks[seat - 1]);
        localInventoryUI.Rebuild(racks[seat - 1]);
        localInventoryUI.SetActivePlayer(true, true);

        var slots = localInventoryUI.GetComponentsInChildren<InventorySlotUI>(true);
        foreach (var slot in slots)
            slot.SetRack(racks[seat - 1]);
    }

    void UpdateUI()
    {
        if (!IsSpawned) return;

        bool sim = isSimulating.Value;
        int seatIdx = currentTurnSeatIndex.Value;
        int seat = seatIdx + 1;

        if (turnLabel != null)
            turnLabel.text = sim ? "Simulating…" :
                             mySeat == seat ? "Your Turn!" :
                             $"Player {seat}'s Turn";

        if (seatIdx != lastBoardSeat)
        {
            UpdateBoardMaterial(seatIdx);
            lastBoardSeat = seatIdx;
        }


        int myIdx = mySeat - 1;
        if (localInventoryUI != null && myIdx >= 0)
        {
            bool canPlay = IsMyTurn && !sim && !gameOver.Value;
            localInventoryUI.SetActivePlayer(canPlay, canPlay);
        }
    }

    void UpdateBoardMaterial(int seatIdx)
    {
        if (boardRenderer == null)
            return;

        if (seatMaterials == null)
            return;

        if (seatIdx < 0 || seatIdx >= seatMaterials.Length)
            return;

        boardRenderer.material = seatMaterials[seatIdx];
    }

    public bool CanLocalPlayerPlace()
    {
        if (isSimulating.Value || gameOver.Value) return false;
        if (gameOver.Value) return false;
        return mySeat > 0 && CurrentSeat == mySeat;
    }

    public void RestartGame()
    {
        Time.timeScale = 1f;
        if (IsServer)
            DoRestart();
        else
            RequestRestartGameServerRpc();
    }
    int[] GetCurrentCounts()
    {
        var c = new int[racks.Length];
        for (int i = 0; i < racks.Length; i++)
            c[i] = racks[i] != null ? racks[i].Count : 0;
        return c;
    }

    long PairKey(MagnetPiece a, MagnetPiece b)
    {
        int id1 = a.GetInstanceID(), id2 = b.GetInstanceID();
        if (id1 > id2) { int t = id1; id1 = id2; id2 = t; }
        return ((long)id1 << 32) | (uint)id2;
    }

    public void PlayAgain()
    {
        Time.timeScale = 1f;

        if (!IsServer)
            return;

        NetworkManager.Singleton.SceneManager.LoadScene(
            SceneManager.GetActiveScene().name,
            LoadSceneMode.Single);
    }

    void EndSessionAfterDisconnect()
    {
        if (NetworkManager.Singleton != null)
            NetworkManager.Singleton.Shutdown();

        SceneManager.LoadScene(lobbySceneIndex);
    }
    void RefreshWaitingLabel()
    {
        if (!IsServer) return;

        int expected = Mathf.Clamp(GameModeData.PlayerCount, 2, 4);
        bool shouldShow = !matchInitialized &&
                          !gameOver.Value &&
                          !disconnectGraceActive.Value &&
                          connectedClients.Count < expected;

        string text = $"Waiting for players ({connectedClients.Count}/{expected})";
        SetWaitingLabelClientRpc(shouldShow, text);
    }
    void DoRestart()
    {
        Time.timeScale = 1f;

        connectedClients.Clear();
        clientSeatMap.Clear();
        gameStarted = false;
        matchInitialized = false;
        sessionClosing = false;

        disconnectGraceActive.Value = false;
        disconnectGraceTimeLeft.Value = 0f;
        gameOver.Value = false;
        isSimulating.Value = false;
        networkTimeLeft.Value = 0f;
        currentTurnSeatIndex.Value = 0;

        if (NetworkManager.Singleton != null &&
            NetworkManager.Singleton.SceneManager != null)
        {
            NetworkManager.Singleton.SceneManager.LoadScene(
                SceneManager.GetActiveScene().name,
                LoadSceneMode.Single);
        }
    }
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    void RequestRestartGameServerRpc()
    {
        DoRestart();
    }

}