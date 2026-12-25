using System;
using System.Collections.Generic;
using UnityEngine;

/// Likes-driven guest. Day visitors only use facilities; overnight guests also book a room.
/// Sits on the customer prefab next to CustomerMovement.
[RequireComponent(typeof(CustomerMovement))]
public class GuestBrain : MonoBehaviour
{
    enum State { Entering, GoingToReception, CheckingIn, GoingToRoom, Idle, Navigating, Wandering, Using, Leaving }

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

    public static event Action<int> OnGuestPaid;                    // EconomyManager subscribes
    public static event Action<int, Vector3> OnGuestPaidAtPosition; // Optional floating-text / VFX hook

    [Header("Money")]
    [Tooltip("Large starting cash so guests rarely fail price checks.")]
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
    [Tooltip("Separate child SpriteRenderer above the guest for craving/checkout icons.")]
    public SpriteRenderer bubbleRenderer;
    public Vector3 bubbleLocalOffset = new(0f, 0.85f, 0f);
    [Tooltip("Optional fallback sprite if a specific FacilityType has no icon assigned.")]
    public Sprite defaultBubbleSprite;
    public Sprite checkoutBubbleSprite;
    public List<FacilityBubbleIcon> facilityIcons = new();
    [Tooltip("Optional floating text / popup prefab spawned when a guest pays.")]
    public GameObject paymentPopupPrefab;

    [Header("Bubble Bobbing")]
    public bool animateBubbleBob = true;
    public float bubbleBobHeight = 0.04f;
    public float bubbleBobSpeed = 3.5f;

    [Header("Isometric Sorting")]
    public bool useDynamicDepthOnRoad = true;
    public int depthPrecision = 100;
    [Tooltip("Minimum sortingOrder on the road so guests never render underneath ground/path tiles.")]
    public int minRoadSortingOrder = 10;
    public int roadSortingOffset = 10;
    public int usingOrderAboveFacility = 1;

    public bool debugLog = true;

    [Header("Runtime (read only)")]
    public List<Like> likes = new();
    public bool isOvernight;

    CustomerMovement move;
    SpriteRenderer bodySpriteRenderer;
    State state = State.Entering;
    Facility target, bookedRoom;
    Like targetLike;
    Vector3 entryPoint, exitPoint, receptionPoint;
    bool hasReceptionPoint;
    bool wantsOvernight;
    bool waitingAtReception;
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

    /// Random liked facility types. Lodging (Room, Lodge) is never a "like".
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

    /// Overnight guests request a room at reception. A room is not reserved
    /// until check-in finishes, so the guest never books one before arriving.
    public void Init(Vector3 entry, Vector3 exit, int startCash, List<Like> guestLikes, bool requestOvernight, Transform receptionSpot = null)
    {
        move = GetComponent<CustomerMovement>();
        BindRenderers();

        entryPoint = entry;
        exitPoint = exit;

        int fallbackCash = Mathf.Max(1000, defaultStartCash);
        cash = startCash > 0 ? Mathf.Max(startCash, fallbackCash) : fallbackCash;

        likes = guestLikes ?? new List<Like>();
        bookedRoom = null;
        wantsOvernight = requestOvernight;
        isOvernight = false;
        waitingAtReception = false;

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

    // Backwards-compatible overload for any older scene script calling Init with a room.
    // The supplied room is released and booking still happens at reception.
    public void Init(Vector3 entry, Vector3 exit, int startCash, List<Like> guestLikes, Facility room, Transform receptionSpot = null)
    {
        if (room != null)
            room.Leave();
        Init(entry, exit, startCash, guestLikes, room != null, receptionSpot);
    }

    void BindRenderers()
    {
        var anim = GetComponent<CustomerVisualAnimator>();
        if (anim != null)
        {
            var animRenderer = anim.GetComponentInChildren<SpriteRenderer>(true);
            if (animRenderer != null && animRenderer != bubbleRenderer)
                bodySpriteRenderer = animRenderer;
        }

        if (bodySpriteRenderer == null)
        {
            foreach (var sr in GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (sr != null && sr != bubbleRenderer)
                {
                    bodySpriteRenderer = sr;
                    break;
                }
            }
        }

        if (bubbleRenderer != null)
        {
            if (bubbleRenderer == bodySpriteRenderer)
            {
                bubbleRenderer = null;
                if (debugLog)
                    Debug.LogWarning("[Guest] bubbleRenderer matched body SpriteRenderer; assign a separate child SpriteRenderer for the bubble.", this);
            }
            else
            {
                bubbleRenderer.transform.localPosition = bubbleLocalOffset;
                bubbleRenderer.enabled = false;
            }
        }
    }

    void OnEnteredResort()
    {
        // Day visitors can start enjoying facilities immediately. Overnight
        // guests must visit reception before any room is selected/reserved.
        if (wantsOvernight && hasReceptionPoint)
        {
            state = State.GoingToReception;
            UpdateThoughtBubble();
            if (move.WalkTo(receptionPoint, OnReachedReception))
                return;

            if (debugLog)
                Debug.LogWarning("[Guest] Could not find a walkable route to reception. Treating this guest as a day visitor.", this);
        }
        else if (wantsOvernight && debugLog)
        {
            Debug.LogWarning("[Guest] Overnight guest has no Reception Spot assigned/found. Treating this guest as a day visitor.", this);
        }

        wantsOvernight = false;
        isOvernight = false;
        state = State.Idle;
        UpdateThoughtBubble();
    }

    void OnReachedReception()
    {
        state = State.CheckingIn;
        waitingAtReception = true;
        idleTimer = Mathf.Max(0.1f, receptionWaitSeconds);
        UpdateThoughtBubble();
    }

    void BookRoomAtReception()
    {
        waitingAtReception = false;
        Facility room = FacilityRegistry.FindFreeRoom();

        // Reserve only after the guest reaches reception and completes check-in.
        if (room == null || !room.TryEnter())
        {
            if (debugLog)
                Debug.Log("[Guest] No rooms available after reception check-in; continuing as a day visitor.", this);
            wantsOvernight = false;
            isOvernight = false;
            state = State.Idle;
            idleTimer = 0.5f;
            UpdateThoughtBubble();
            return;
        }

        bookedRoom = room;
        isOvernight = true;
        GoToBookedRoom();
    }

    void GoToBookedRoom()
    {
        if (bookedRoom == null)
        {
            isOvernight = false;
            state = State.Idle;
            UpdateThoughtBubble();
            return;
        }

        state = State.GoingToRoom;
        UpdateThoughtBubble();
        if (!move.WalkTo(bookedRoom.UsePosition, OnCheckedIn))
        {
            if (debugLog)
                Debug.LogWarning("[Guest] No walkable route to booked room " + bookedRoom.name, this);
            bookedRoom.Leave();
            bookedRoom = null;
            isOvernight = false;
            wantsOvernight = false;
            state = State.Idle;
            UpdateThoughtBubble();
        }
    }

    void OnCheckedIn()
    {
        // Room fee is charged upon checkout, not when the guest reaches the room.
        state = State.Idle;
        idleTimer = 0.5f;
        UpdateThoughtBubble();
    }

    void Update()
    {
        if (move == null) return;
        float dt = Time.deltaTime;
        age += dt;

        if (state != State.Using && state != State.Entering && state != State.GoingToReception && state != State.CheckingIn && state != State.GoingToRoom)
            foreach (var l in likes)
                l.craving = Mathf.Min(100f, l.craving + l.strength * cravingPerSecond * dt);

        if (state == State.CheckingIn && waitingAtReception && !move.IsMoving)
        {
            idleTimer -= dt;
            if (idleTimer <= 0f)
                BookRoomAtReception();
        }

        if (state != State.Leaving && state != State.Entering && state != State.GoingToReception && state != State.CheckingIn && state != State.GoingToRoom)
        {
            bool broke = !isOvernight && cash < 5;
            bool unhappy = age > graceSeconds && Mood < leaveMood;
            bool timeUp = age >= visitLimit && (state == State.Idle || state == State.Wandering);
            if (broke || unhappy || timeUp) StartLeaving();
        }

        if (state == State.Idle) TickIdle(dt);
        else if (state == State.Using) TickUsing(dt);

        UpdateThoughtBubble();
    }

    void LateUpdate()
    {
        if (bodySpriteRenderer != null)
        {
            if (!bodySpriteRenderer.enabled)
                bodySpriteRenderer.enabled = true;

            if (state == State.Using && target != null)
            {
                int facilityOrder = target.GetSortingOrder(minRoadSortingOrder);
                bodySpriteRenderer.sortingOrder = facilityOrder + usingOrderAboveFacility;
            }
            else if (useDynamicDepthOnRoad)
            {
                int depthOrder = Mathf.RoundToInt(-transform.position.y * depthPrecision) + roadSortingOffset;
                bodySpriteRenderer.sortingOrder = Mathf.Max(minRoadSortingOrder, depthOrder);
            }
        }

        if (bubbleRenderer != null)
        {
            Vector3 bobOffset = Vector3.zero;
            if (animateBubbleBob && bubbleRenderer.enabled)
            {
                float phase = (Time.time + (GetInstanceID() & 0xFF) * 0.13f) * bubbleBobSpeed;
                bobOffset.y = Mathf.Sin(phase) * bubbleBobHeight;
            }

            bubbleRenderer.transform.localPosition = bubbleLocalOffset + bobOffset;

            if (bubbleRenderer.enabled)
            {
                int baseOrder = bodySpriteRenderer != null ? bodySpriteRenderer.sortingOrder : minRoadSortingOrder;
                bubbleRenderer.sortingOrder = baseOrder + 5;
            }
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
                UpdateThoughtBubble();
                return;
            }
            if (debugLog) Debug.LogWarning("[Guest] no walkable route to " + f.name, this);
            f.Leave();
        }

        if (move.WalkToRandomTile(() => state = State.Idle)) state = State.Wandering;
        UpdateThoughtBubble();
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
        UpdateThoughtBubble();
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
        }

        state = State.Leaving;
        UpdateThoughtBubble();

        bool ok = move.WalkTo(entryPoint, () => move.WalkDirect(exitPoint, DestroySprite));
        if (!ok) move.WalkDirect(exitPoint, DestroySprite);
    }

    void DestroySprite()
    {
        move.Finish();
    }

    void UpdateThoughtBubble()
    {
        if (state == State.Using || state == State.Entering)
        {
            SetBubble(null);
            return;
        }

        if (state == State.Leaving)
        {
            Sprite leaveIcon = checkoutBubbleSprite != null ? checkoutBubbleSprite : defaultBubbleSprite;
            SetBubble(leaveIcon, "Checkout");
            return;
        }

        if (state == State.GoingToReception || state == State.CheckingIn || state == State.GoingToRoom)
        {
            Sprite roomIcon = GetIconForType(FacilityType.Room);
            SetBubble(roomIcon != null ? roomIcon : defaultBubbleSprite, FacilityType.Room.ToString());
            return;
        }

        if (state == State.Navigating && target != null)
        {
            Sprite targetIcon = GetIconForType(target.type);
            SetBubble(targetIcon != null ? targetIcon : defaultBubbleSprite, target.type.ToString());
            return;
        }

        Like topLike = GetHighestCravingLike();
        if (topLike != null && topLike.craving >= seekThreshold)
        {
            Sprite likeIcon = GetIconForType(topLike.type);
            SetBubble(likeIcon != null ? likeIcon : defaultBubbleSprite, topLike.type.ToString());
        }
        else
        {
            SetBubble(null);
        }
    }

    Sprite GetIconForType(FacilityType type)
    {
        for (int i = 0; i < facilityIcons.Count; i++)
        {
            if (facilityIcons[i].type == type && facilityIcons[i].icon != null)
                return facilityIcons[i].icon;
        }
        return defaultBubbleSprite;
    }

    Like GetHighestCravingLike()
    {
        Like best = null;
        float bestScore = float.NegativeInfinity;

        for (int i = 0; i < likes.Count; i++)
        {
            Like l = likes[i];
            float score = l.craving * l.strength;
            if (score > bestScore)
            {
                bestScore = score;
                best = l;
            }
        }

        return best;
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

    void SetBubble(Sprite sprite, string context = null)
    {
        if (bodySpriteRenderer != null && !bodySpriteRenderer.enabled)
            bodySpriteRenderer.enabled = true;

        if (bubbleRenderer == null || bubbleRenderer == bodySpriteRenderer)
            return;

        bubbleRenderer.sprite = sprite;
        bubbleRenderer.enabled = sprite != null;

        if (debugLog && sprite == null && !string.IsNullOrEmpty(context))
            Debug.Log($"[Guest] No bubble sprite configured for {context}.", this);
    }

    /*Sprite GetIconForType(FacilityType type)
    {
        for (int i = 0; i < facilityIcons.Count; i++)
        {
            if (facilityIcons[i].type == type && facilityIcons[i].icon != null)
                return facilityIcons[i].icon;
        }
        return defaultBubbleSprite;
    }*/

    void OnDestroy()
    {
        if (target != null) target.Leave();
        if (bookedRoom != null) bookedRoom.Leave();
    }
}