using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;
using System.Collections;
using System.Collections.Generic;

public class GameManager : MonoBehaviour
{
    public static GameManager Instance;

    [Header("References")]
    [SerializeField] int mainMenuSceneIndex = 0;
    public PillBoard board;
    public GameObject magnetPrefab;
    public TextMeshProUGUI turnLabel;
    public TextMeshProUGUI p1TimerLabel;
    public TextMeshProUGUI p2TimerLabel;
    public TextMeshProUGUI p1CountLabel;
    public TextMeshProUGUI p2CountLabel;
    public GameObject winPanel;
    [SerializeField] GameObject gameplayUI;
    public TextMeshProUGUI winLabel;
    public MeshRenderer boardRenderer;
    public Material matA;
    public Material matB;

    [Header("Inventory")]
    public InventoryRack p1Rack;
    public InventoryRack p2Rack;
    public InventoryUI p1InventoryUI;
    public InventoryUI p2InventoryUI;

    [Header("Rules")]
    public int startingMagnets = 10;
    public float turnDuration = 10f;
    public float settleDelay = 1.5f;
    public bool player1NorthUp = true;

    [Header("Audio")]
    public AudioClip placeSound;
    public AudioClip collideSound;
    public AudioClip tickSound;

    public bool IsSimulating => simulating;
    public int CurrentPlayer => currentPlayer;

    int currentPlayer = 1;
    int lastPlacedPlayer = 1;
    bool simulating = false;
    bool collisionOccured = false;
    float timeLeft;
    bool timerRunning = false;

    readonly List<MagnetPiece> p1OnBoard = new();
    readonly List<MagnetPiece> p2OnBoard = new();
    readonly HashSet<long> processedCollisionPairs = new();
    bool turnSwitchQueued = false;
    bool anyCollisionOccurredThisTurn = false;

    AudioSource audioSource;
    Coroutine settleRoutine;

    void Awake()
    {
        Instance = this;
        audioSource = GetComponent<AudioSource>();
    }

    // Clears the static Instance when this component is disabled.
    // Without this, MagnetCollision would still fire OnMagnetsCollide
    // on a disabled manager when the online scene loads.
    void OnDisable()
    {
        if (Instance == this) Instance = null;
    }

    void Start()
    {
        if (p1Rack == null || p2Rack == null)
        { Debug.LogError("GameManager: p1Rack or p2Rack not assigned!"); return; }

        if (p1Rack == p2Rack)
        { Debug.LogError("p1Rack and p2Rack point to the SAME object!"); return; }

        p1InventoryUI.Initialize(p1Rack);
        p2InventoryUI.Initialize(p2Rack);
        if (winPanel != null) winPanel.SetActive(false);

        for (int i = 0; i < startingMagnets; i++)
        {
            var m1 = Instantiate(magnetPrefab).GetComponent<MagnetPiece>();
            p1Rack.TryPlacePieceInFirstFreeSlot(m1, 1);

            var m2 = Instantiate(magnetPrefab).GetComponent<MagnetPiece>();
            p2Rack.TryPlacePieceInFirstFreeSlot(m2, 2);
        }

        UpdateUI();
        StartTurn();
    }

    // ?? Turn logic ???????????????????????????????????????????????????

    void StartTurn()
    {
        if (MagnetPlacer.Instance != null)
            MagnetPlacer.Instance.ForceCleanup();

        processedCollisionPairs.Clear();
        turnSwitchQueued = false;
        anyCollisionOccurredThisTurn = false;
        collisionOccured = false;

        int p1Count = CountInRack(1);
        int p2Count = CountInRack(2);

        if (p1Count <= 0 && p2Count <= 0)
        {
            DeclareDraw("Both players finished their magnets at the same time!");
            return;
        }

        if (p1Count <= 0)
        {
            DeclareWinner(1, "Player 1 finished all magnets first!");
            return;
        }

        if (p2Count <= 0)
        {
            DeclareWinner(2, "Player 2 finished all magnets first!");
            return;
        }

        timeLeft = turnDuration;
        timerRunning = true;
        simulating = false;
        UpdateUI();
    }

    void Update()
    {
        if (!timerRunning) return;

        timeLeft -= Time.deltaTime;

        string display = Mathf.CeilToInt(Mathf.Max(timeLeft, 0f)).ToString();
        Color col = timeLeft <= 3f ? Color.red : Color.white;

        if (p1TimerLabel != null)
        {
            p1TimerLabel.text = currentPlayer == 1 ? display : "";
            p1TimerLabel.color = col;
        }

        if (p2TimerLabel != null)
        {
            p2TimerLabel.text = currentPlayer == 2 ? display : "";
            p2TimerLabel.color = col;
        }

        if (tickSound != null && timeLeft <= 3f && timeLeft > 0f)
        {
            if (Mathf.FloorToInt(timeLeft) != Mathf.FloorToInt(timeLeft + Time.deltaTime))
                audioSource.PlayOneShot(tickSound);
        }

        if (timeLeft <= 0f)
        {
            timerRunning = false;
            SwitchTurn();
        }
    }

    void EnterSimulation()
    {
        simulating = true;
        timerRunning = false;
        QueueUIRefresh();
    }

    void ExitSimulation()
    {
        simulating = false;
        QueueUIRefresh();
    }

    // ?? Placement ????????????????????????????????????????????????????

    public bool TryPlaceMagnet(MagnetPiece piece, Vector3 worldPos)
    {
        if (piece == null) return false;
        if (!timerRunning)
        {
            Debug.Log("BLOCKED: timer not running");
            return false;
        }
        if (simulating)
        {
            Debug.Log("BLOCKED: simulating");
            return false;
        }
        if (piece.Owner != currentPlayer)
        {
            Debug.Log($"BLOCKED: wrong owner. piece.Owner={piece.Owner}, currentPlayer={currentPlayer}");
            return false;
        }
        if (!piece.IsInInventory) return false;
        if (board == null || !board.IsInsidePill(worldPos)) return false;

        var mf = piece.GetComponent<MagneticForce>();
        if (mf != null)
            mf.northPoleUp = currentPlayer == 1 ? player1NorthUp : !player1NorthUp;

        var rack = currentPlayer == 1 ? p1Rack : p2Rack;
        if (rack == null) return false;

        rack.RemoveFromRack(piece);

        piece.PutOnBoard(new Vector3(worldPos.x, 0.15f, worldPos.z));

        if (currentPlayer == 1) p1OnBoard.Add(piece);
        else p2OnBoard.Add(piece);

        lastPlacedPlayer = currentPlayer;

        if (placeSound != null) audioSource.PlayOneShot(placeSound);

        EnterSimulation();

        if (settleRoutine != null) StopCoroutine(settleRoutine);
        settleRoutine = StartCoroutine(ResolveAfterPlacement());

        return true;
    }

    IEnumerator ResolveAfterPlacement()
    {
        yield return new WaitForSecondsRealtime(settleDelay);

        if (anyCollisionOccurredThisTurn)
        {
            ExitSimulation();
            yield break;
        }

        CheckOutOfBounds();
        ExitSimulation();
        SwitchTurn();
    }

    void SwitchTurn()
    {
        currentPlayer = currentPlayer == 1 ? 2 : 1;
        UpdateBoardMaterial(currentPlayer);
        StartTurn();
    }

    public void UpdateBoardMaterial(int player)
    {
        var mats = boardRenderer.materials;
        if (mats.Length < 2) return;
        mats[1] = player == 1 ? matA : matB;
        boardRenderer.materials = mats;
    }

    // ?? Collision ????????????????????????????????????????????????????

    public void OnMagnetsCollide(MagnetPiece a, MagnetPiece b)
    {
        if (a == null || b == null || a == b) return;

        long pairKey = GetPairKey(a, b);
        if (processedCollisionPairs.Contains(pairKey)) return;
        processedCollisionPairs.Add(pairKey);
        anyCollisionOccurredThisTurn = true;

        if (collideSound != null) audioSource.PlayOneShot(collideSound);

        if (settleRoutine != null)
        {
            StopCoroutine(settleRoutine);
            settleRoutine = null;
        }

        if (!collisionOccured)
        {
            collisionOccured = true;
            simulating = false;
            timerRunning = false;
            QueueUIRefresh();
        }

        ReturnMagnetToRack(a, lastPlacedPlayer);
        ReturnMagnetToRack(b, lastPlacedPlayer);

        QueueUIRefresh();

        if (!turnSwitchQueued)
        {
            turnSwitchQueued = true;
            StartCoroutine(PauseThenSwitch(1f));
        }
    }

    void ReturnMagnetToRack(MagnetPiece piece, int receivingPlayer)
{
    if (piece == null) return;

    // Önce iki rack’ten de temizle; stale dictionary kalmasýn.
    p1Rack?.RemoveFromRack(piece);
    p2Rack?.RemoveFromRack(piece);

    p1OnBoard.Remove(piece);
    p2OnBoard.Remove(piece);

    var rack = receivingPlayer == 1 ? p1Rack : p2Rack;
    if (rack == null) return;

    bool placed = rack.TryPlacePieceInFirstFreeSlot(piece, receivingPlayer);
    if (!placed)
    {
        Debug.LogError($"ReturnMagnetToRack failed for {piece.name} -> player {receivingPlayer}");
    }
}

    void CheckOutOfBounds()
    {
        var all = new List<MagnetPiece>();
        all.AddRange(p1OnBoard);
        all.AddRange(p2OnBoard);

        foreach (var piece in all)
        {
            if (piece == null || piece.IsInInventory) continue;
            if (board != null && board.IsInsidePill(piece.transform.position)) continue;
            ReturnMagnetToRack(piece, piece.Owner);
        }

        QueueUIRefresh();
    }

    IEnumerator PauseThenSwitch(float delay)
    {
        yield return new WaitForSeconds(delay);
        SwitchTurn();
    }

    // ?? UI ???????????????????????????????????????????????????????????

    void UpdateUI()
    {
        if (turnLabel != null)
            turnLabel.text = simulating ? "Simulating..." : $"Player {currentPlayer}'s turn";

        if (simulating)
        {
            if (p1TimerLabel != null) p1TimerLabel.text = "";
            if (p2TimerLabel != null) p2TimerLabel.text = "";
        }

        int p1Count = CountInRack(1);
        int p2Count = CountInRack(2);

        if (p1CountLabel != null) p1CountLabel.text = $"{p1Count}";
        if (p2CountLabel != null) p2CountLabel.text = $"{p2Count}";

        bool p1Active = currentPlayer == 1 && !simulating;
        bool p2Active = currentPlayer == 2 && !simulating;

        if (p1InventoryUI != null)
        {
            p1InventoryUI.Rebuild(p1Rack);
            p1InventoryUI.SetActivePlayer(p1Active, p1Active);
        }

        if (p2InventoryUI != null)
        {
            p2InventoryUI.Rebuild(p2Rack);
            p2InventoryUI.SetActivePlayer(p2Active, p2Active);
        }
    }

    // ?? Win / draw ???????????????????????????????????????????????????

    void DeclareWinner(int winner, string reason)
    {
        timerRunning = false; simulating = false;
        if (settleRoutine != null) { StopCoroutine(settleRoutine); settleRoutine = null; }
        if (winPanel != null) winPanel.SetActive(true);
        if (gameplayUI != null) gameplayUI.SetActive(false);
        if (winLabel != null) winLabel.text = $"Player {winner} wins!\n{reason}";
        Time.timeScale = 0f;
    }

    void DeclareDraw(string reason)
    {
        timerRunning = false; simulating = false;
        if (settleRoutine != null) { StopCoroutine(settleRoutine); settleRoutine = null; }
        if (winPanel != null) winPanel.SetActive(true);
        if (gameplayUI != null) gameplayUI.SetActive(false);
        if (winLabel != null) winLabel.text = $"Draw!\n{reason}";
        Time.timeScale = 0f;
    }

    // ?? Public queries ???????????????????????????????????????????????

    public bool CanCurrentPlayerPlaceMagnet()
    {
        if (simulating || !timerRunning) return false;
        return CountInRack(currentPlayer) > 0;
    }

    public bool IsCurrentPlayer(int player) => currentPlayer == player;

    public void RestartGame()
    {
        Time.timeScale = 1f;
        StartCoroutine(DoRestart());
    }
    public void OnBack()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(mainMenuSceneIndex);
    }

    // ?? Helpers ??????????????????????????????????????????????????????

    int CountInRack(int player)
    {
        var rack = player == 1 ? p1Rack : p2Rack;
        return rack != null ? rack.Count : 0;
    }

    long GetPairKey(MagnetPiece a, MagnetPiece b)
    {
        int id1 = a.GetInstanceID(), id2 = b.GetInstanceID();
        if (id1 > id2) { int t = id1; id1 = id2; id2 = t; }
        return ((long)id1 << 32) | (uint)id2;
    }

    IEnumerator DoRestart()
    {
        yield return null;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }
    bool uiRefreshQueued = false;

    void QueueUIRefresh()
    {
        if (uiRefreshQueued) return;
        uiRefreshQueued = true;
        StartCoroutine(RefreshUIEndOfFrame());
    }

    IEnumerator RefreshUIEndOfFrame()
    {
        yield return new WaitForEndOfFrame();
        uiRefreshQueued = false;
        UpdateUI();
    }
}