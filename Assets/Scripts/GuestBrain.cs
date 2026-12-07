using System;
using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(CustomerMovement))]
public class GuestBrain : MonoBehaviour
{
    enum State { Entering, GoingToReception, CheckingIn, Idle, Navigating, Wandering, Using, Leaving }

    [Serializable]
    public class Like
    {
        public FacilityType type;
        public float strength;   // 0.6 = mild fan, 1.4 = obsessed
        public float craving;    // 0..100, rises over time, drops when they visit
        public int visits;
    }

    [Serializable]
    public struct FacilityBubbleIcon
    {
        public FacilityType type;
        public Sprite icon;
    }

    public static event Action<int> OnGuestPaid;                          // EconomyManager subscribes
    public static event Action<int, Vector3> OnGuestPaidAtPosition;       // Optional floating-text / VFX hook

    [Header("Money")]
    public int defaultStartCash = 5000;

    [Header("Behaviour")]
    public float cravingPerSecond = 3f;
    public float seekThreshold = 20f;
    public float leaveMood = 20f;
    public float graceSeconds = 20f;
    public float receptionWaitSeconds = 1.2f;

    [Header("Visit length (seconds)")]
    public Vector2 dayVisitSeconds = new(90f, 180f);
    public Vector2 overnightStaySeconds = new(150f, 300f);

    [Header("Visual Bubbles & Popups")]
    [Tooltip("Optional child SpriteRenderer above the guest for craving/checkout icons.")]
    public SpriteRenderer bubbleRenderer;
    public Vector3 bubbleLocalOffset = new Vector3(0f, 0.85f, 0f);
    public Sprite checkoutBubbleSprite;
    public List<FacilityBubbleIcon> facilityIcons = new();
    [Tooltip("Optional floating text / popup prefab spawned when a guest pays.")]
    public GameObject paymentPopupPrefab;

    [Header("Isometric Sorting")]
    public bool useDynamicDepthOnRoad = true;
    public int depthPrecision = 100;
    public int roadSortingOffset = 0;
    public int usingOrderAboveFacility = 1;

    public bool debugLog = true;

    [Header("Runtime (read only)")]
    public List<Like> likes = new();
    public bool isOvernight;

    CustomerMovement move;
    SpriteRenderer visualSpriteRenderer;
    State state = State.Entering;
    Facility target, bookedRoom;
    Like targetLike;
    Vector3 entryPoint, exitPoint, receptionPoint;
    bool hasReceptionPoint;
    int cash;
    float age, idleTimer, useTimer, visitLimit;

    public float Mood
    {
        get
        {
            if (likes.Count == 0) return 100f;
            float s = 0; foreach (var l in likes) s += l.craving;
            return 100f - s / likes.Count;
        }
    }

    public static List<Like> RollLikes(List<FacilityType> available, int minLikes, int maxLikes, Vector2 strengthRange)
    {
        var pool = new List<FacilityType>(available);
        pool.RemoveAll(Facility.IsLodgingType);
        int n = Mathf.Min(UnityEngine.Random.Range(minLikes, maxLikes + 1), pool.Count);
        var result = new List<Like>();
        for (int i = 0; i < n; i++)
        {
            int idx = UnityEngine.Random.Range(0, pool.Count);
            result.Add(new Like
            {
                type = pool[idx],
                strength = UnityEngine.Random.Range(strengthRange.x, strengthRange.y),
                craving = UnityEngine.Random.Range(0f, 30f)
            });
            pool.RemoveAt(idx);
        }
        return result;
    }

    public void Init(Vector3 entry, Vector3 exit, int startCash, List<Like> guestLikes, Facility room, Transform receptionSpot = null)
    {
        move = GetComponent<CustomerMovement>();
        visualSpriteRenderer = GetComponentInChildren<SpriteRenderer>(true);
        if (bubbleRenderer != null)
            bubbleRenderer.transform.localPosition = bubbleLocalOffset;

        entryPoint = entry;
        exitPoint = exit;

        int fallbackCash = Mathf.Max(1000, defaultStartCash);
        cash = startCash > 0 ? Mathf.Max(startCash, fallbackCash) : fallbackCash;

        likes = guestLikes;
        bookedRoom = room;
        isOvernight = room != null;

        if (receptionSpot != null)
        {
            receptionPoint = receptionSpot.position;
            hasReceptionPoint = true;
        }
        else
        {
            var recObj = GameObject.Find("Resort_Reception");
            if (recObj != null)
            {
                receptionPoint = recObj.transform.position;
                hasReceptionPoint = true;
            }
        }

        var r = isOvernight ? overnightStaySeconds : dayVisitSeconds;
        visitLimit = UnityEngine.Random.Range(r.x, r.y);
        SetBubble(null);
        move.WalkDirect(entryPoint, OnEnteredResort);
    }

    void OnEnteredResort()
    {
        if (!isOvernight || bookedRoom == null)
        {
            state = State.Idle;
            SetBubble(null);
            return;
        }

        if (hasReceptionPoint)
        {
            state = State.GoingToReception;
            SetBubble(GetIconForType(FacilityType.Room));
            if (move.WalkTo(receptionPoint, OnReachedReception))
                return;
        }

        GoToBookedRoom();
    }

    void OnReachedReception()
    {
        state = State.CheckingIn;
        idleTimer = receptionWaitSeconds;
    }

    void GoToBookedRoom()
    {
        if (bookedRoom == null)
        {
            isOvernight = false;
            state = State.Idle;
            SetBubble(null);
            return;
        }

        state = State.CheckingIn;
        SetBubble(GetIconForType(FacilityType.Room));
        if (!move.WalkTo(bookedRoom.UsePosition, OnCheckedIn))
        {
            bookedRoom.Leave();
            bookedRoom = null;
            isOvernight = false;
            state = State.Idle;
            SetBubble(null);
        }
    }

    void OnCheckedIn()
    {
        state = State.Idle;
        idleTimer = 0.5f;
        SetBubble(null);
    }

    void Update()
    {
        if (move == null) return;
        float dt = Time.deltaTime;
        age += dt;

        if (state != State.Using && state != State.Entering && state != State.GoingToReception && state != State.CheckingIn)
            foreach (var l in likes)
                l.craving = Mathf.Min(100f, l.craving + l.strength * cravingPerSecond * dt);

        if (state == State.CheckingIn && bookedRoom != null && !move.IsMoving)
        {
            idleTimer -= dt;
            if (idleTimer <= 0f)
                GoToBookedRoom();
        }

        if (state != State.Leaving && state != State.Entering && state != State.GoingToReception && state != State.CheckingIn)
        {
            bool broke = !isOvernight && cash < 5;
            bool unhappy = age > graceSeconds && Mood < leaveMood;
            bool timeUp = age >= visitLimit && (state == State.Idle || state == State.Wandering);
            if (broke || unhappy || timeUp) StartLeaving();
        }

        if (state == State.Idle) TickIdle(dt);
        else if (state == State.Using) TickUsing(dt);
    }

    void LateUpdate()
    {
        if (visualSpriteRenderer == null) return;

        if (state == State.Using && target != null)
        {
            int facilityOrder = target.GetSortingOrder(0);
            visualSpriteRenderer.sortingOrder = facilityOrder + usingOrderAboveFacility;
        }
        else if (useDynamicDepthOnRoad)
        {
            visualSpriteRenderer.sortingOrder = Mathf.RoundToInt(-transform.position.y * depthPrecision) + roadSortingOffset;
        }

        if (bubbleRenderer != null && bubbleRenderer.enabled)
        {
            bubbleRenderer.sortingOrder = visualSpriteRenderer.sortingOrder + 5;
        }
    }

    void TickIdle(float dt)
    {
        idleTimer -= dt;
        if (idleTimer > 0) return;
        idleTimer = 1f;

        var order = new List<Like>(likes);
        order.Sort((a, b) => (b.craving * b.strength).CompareTo(a.craving * a.strength));

        foreach (var l in order)
        {
            if (l.craving < seekThreshold) break;
            var f = FacilityRegistry.FindClosest(l.type, transform.position, cash);
            if (debugLog) Debug.Log($"[Guest] likes {l.type} craving={l.craving:F0} cash={cash} facility={(f ? f.name : "NONE")}", this);
            if (f == null || !f.TryEnter()) continue;
            if (move.WalkTo(f.UsePosition, OnArrivedAtFacility))
            {
                target = f;
                targetLike = l;
                state = State.Navigating;
                SetBubble(GetIconForType(l.type));
                return;
            }
            if (debugLog) Debug.LogWarning("[Guest] no walkable route to " + f.name, this);
            f.Leave();
        }

        SetBubble(null);
        if (move.WalkToRandomTile(() => state = State.Idle)) state = State.Wandering;
    }

    void OnArrivedAtFacility()
    {
        int payment = Mathf.Min(cash, target.price);
        cash -= payment;
        target.RecordVisit(payment);
        EmitPayment(payment, transform.position + Vector3.up * 0.7f);
        useTimer = target.useSeconds;
        state = State.Using;
        SetBubble(null);
    }

    void TickUsing(float dt)
    {
        useTimer -= dt;
        targetLike.craving = Mathf.Max(0f, targetLike.craving - (100f / Mathf.Max(0.1f, target.useSeconds)) * dt);
        if (useTimer > 0) return;

        targetLike.craving = 0f;
        targetLike.visits++;
        target.Leave(); target = null; targetLike = null;
        state = State.Idle; idleTimer = 0.5f;
    }

    void StartLeaving()
    {
        if (target != null) { target.Leave(); target = null; }

        if (bookedRoom != null)
        {
            int roomPayment = Mathf.Min(cash, bookedRoom.price);
            cash -= roomPayment;
            bookedRoom.RecordVisit(roomPayment);
            EmitPayment(roomPayment, transform.position + Vector3.up * 0.7f);
            bookedRoom.Leave();
            bookedRoom = null;
            SetBubble(checkoutBubbleSprite);
        }
        else
        {
            SetBubble(null);
        }

        state = State.Leaving;
        bool ok = move.WalkTo(entryPoint, () => move.WalkDirect(exitPoint, move.Finish));
        if (!ok) move.WalkDirect(exitPoint, move.Finish);
    }

    void EmitPayment(int amount, Vector3 worldPos)
    {
        if (amount <= 0) return;
        OnGuestPaid?.Invoke(amount);
        OnGuestPaidAtPosition?.Invoke(amount, worldPos);

        if (paymentPopupPrefab != null)
        {
            Instantiate(paymentPopupPrefab, worldPos, Quaternion.identity);
        }
    }

    void SetBubble(Sprite sprite)
    {
        if (bubbleRenderer == null) return;
        bubbleRenderer.sprite = sprite;
        bubbleRenderer.enabled = sprite != null;
    }

    Sprite GetIconForType(FacilityType type)
    {
        for (int i = 0; i < facilityIcons.Count; i++)
        {
            if (facilityIcons[i].type == type)
                return facilityIcons[i].icon;
        }
        return null;
    }

    void OnDestroy()
    {
        if (target != null) target.Leave();
        if (bookedRoom != null) bookedRoom.Leave();
    }
}