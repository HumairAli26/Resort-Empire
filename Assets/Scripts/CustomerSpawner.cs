using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;

public class CustomerSpawner : MonoBehaviour
{
    [Header("Customer Prefab")]
    public GameObject customerPrefab;

    [Header("Customer Sprites")]
    [Tooltip("Default/front-facing sprite for each customer.")]
    public Sprite[] customerSprites;

    [Tooltip("Side-facing sprite at the SAME index as its default sprite.")]
    public Sprite[] sideFacingSprites;

    [Header("Grid References")]
    public Grid grid;
    public GridManager gridManager;

    [Header("Spawn Settings")]
    public Transform spawnPoint;
    [Tooltip("Optional reception spot for overnight check-in. Falls back to finding 'Resort_Reception' in the scene.")]
    public Transform receptionSpot;
    [Tooltip("Minimum seconds between spawn attempts.")]
    public float minSpawnInterval = 5f;
    [Tooltip("Maximum seconds between spawn attempts.")]
    public float maxSpawnInterval = 11f;
    [Tooltip("Chance (0..1) that a spawn tick is skipped so arrivals feel irregular.")]
    [Range(0f, 0.8f)]
    public float skipSpawnChance = 0.35f;
    public int maxCustomers = 10;
    public bool spawnOnStart = false;

    [Header("Guest AI")]
    public bool useGuestAI = true;

    [Range(0, 100)]
    public int overnightGuestChance = 20;

    [Tooltip("Large starting cash so guests can easily afford facilities and room checkout.")]
    public Vector2Int startingCashRange = new Vector2Int(2000, 5000);

    public int minLikes = 1;
    public int maxLikes = 3;

    public Vector2 likeStrengthRange = new Vector2(0.5f, 1.5f);

    [Header("Movement")]
    [Tooltip("Testing only. GuestBrain controls real guest destinations.")]
    public bool autoWander = false;

    [Header("Animation")]
    public bool addVisualAnimatorIfMissing = true;

    [Header("Visitors Counter")]
    public TMP_Text visitorsText;

    private int currentVisitors = 0;

    private readonly List<CustomerMovement> activeCustomers =
        new List<CustomerMovement>();

    private float spawnTimer;

    private void Start()
    {
        if (gridManager == null)
            gridManager = GridManager.Instance;

        if (grid == null && gridManager != null)
        {
            grid = gridManager.GetComponent<Grid>();

            if (grid == null)
                grid = FindFirstObjectByType<Grid>();
        }

        if (receptionSpot == null)
        {
            GameObject receptionObj = GameObject.Find("Resort_Reception");
            if (receptionObj != null)
                receptionSpot = receptionObj.transform;
        }

        if (gridManager == null)
        {
            Debug.LogError(
                "CustomerSpawner: GridManager is missing.", this);
            return;
        }

        if (grid == null)
        {
            Debug.LogError(
                "CustomerSpawner: Grid is missing.", this);
            return;
        }

        if (spawnOnStart)
            SpawnCustomer();

        spawnTimer = GetNextSpawnDelay();
    }

    private void Update()
    {
        RemoveFinishedReferences();

        if (customerPrefab == null ||
            spawnPoint == null ||
            customerSprites == null ||
            customerSprites.Length == 0)
            return;

        spawnTimer -= Time.deltaTime;

        if (spawnTimer <= 0f)
        {
            bool skipThisTick = Random.value < skipSpawnChance;

            if (!skipThisTick && activeCustomers.Count < maxCustomers)
                SpawnCustomer();

            spawnTimer = GetNextSpawnDelay();
        }
    }

    private float GetNextSpawnDelay()
    {
        float minDelay = Mathf.Max(0.2f, minSpawnInterval);
        float maxDelay = Mathf.Max(minDelay, maxSpawnInterval);
        return Random.Range(minDelay, maxDelay);
    }

    public void SpawnCustomer()
    {
        if (customerPrefab == null ||
            spawnPoint == null ||
            grid == null ||
            gridManager == null)
        {
            Debug.LogWarning(
                "CustomerSpawner: Assign prefab, spawn point, Grid " +
                "and GridManager.", this);
            return;
        }

        if (customerSprites == null ||
            customerSprites.Length == 0)
        {
            Debug.LogWarning(
                "CustomerSpawner: Add customer sprites.", this);
            return;
        }

        RemoveFinishedReferences();

        if (activeCustomers.Count >= maxCustomers)
            return;

        GameObject customer = Instantiate(
            customerPrefab,
            spawnPoint.position,
            spawnPoint.rotation);

        CustomerMovement movement =
            customer.GetComponent<CustomerMovement>();

        if (movement == null)
        {
            Debug.LogError(
                "Customer prefab needs CustomerMovement on its root.",
                customer);
            Destroy(customer);
            return;
        }

        SpriteRenderer spriteRenderer =
            customer.GetComponentInChildren<SpriteRenderer>(true);

        if (spriteRenderer == null)
        {
            Debug.LogError(
                "Customer prefab needs a child SpriteRenderer.",
                customer);
            Destroy(customer);
            return;
        }

        // Select a customer identity and its matching side sprite.
        int index = Random.Range(0, customerSprites.Length);
        Sprite normalSprite = customerSprites[index];

        Sprite sideSprite = null;

        if (sideFacingSprites != null &&
            index < sideFacingSprites.Length)
        {
            sideSprite = sideFacingSprites[index];
        }

        if (normalSprite == null)
        {
            Debug.LogWarning(
                "Customer default sprite is missing at index " +
                index + ".", this);
            Destroy(customer);
            return;
        }

        spriteRenderer.sprite = normalSprite;

        if (addVisualAnimatorIfMissing)
        {
            CustomerVisualAnimator visual =
                customer.GetComponent<CustomerVisualAnimator>();

            if (visual == null)
                visual = customer.AddComponent<CustomerVisualAnimator>();

            visual.Initialize(
                spriteRenderer,
                normalSprite,
                sideSprite);
        }

        // Preserve the existing pathfinding setup.
        movement.Setup(this, grid, gridManager);
        activeCustomers.Add(movement);
        currentVisitors++;
        UpdateVisitorsText();

        if (useGuestAI)
        {
            GuestBrain guestBrain = customer.GetComponent<GuestBrain>();

            if (guestBrain == null)
            {
                Debug.LogError(
                    "Customer prefab needs GuestBrain for guest AI.",
                    customer
                );

                Destroy(customer);
                activeCustomers.Remove(movement);
                return;
            }

            List<FacilityType> availableTypes = new List<FacilityType>();
            FacilityRegistry.GetLikeableTypes(availableTypes);

            List<GuestBrain.Like> likes = GuestBrain.RollLikes(
                availableTypes,
                minLikes,
                maxLikes,
                likeStrengthRange
            );

            Facility bookedRoom = null;

            bool wantsRoom = Random.Range(0, 100) < overnightGuestChance;

            if (wantsRoom)
            {
                Facility room = FacilityRegistry.FindFreeRoom();

                if (room != null && room.TryEnter())
                {
                    bookedRoom = room;
                }
            }

            int minCash = Mathf.Max(0, startingCashRange.x);
            int maxCash = Mathf.Max(minCash, startingCashRange.y);
            int startingCash = Random.Range(minCash, maxCash + 1);

            guestBrain.Init(
                spawnPoint.position,
                spawnPoint.position,
                startingCash,
                likes,
                bookedRoom,
                receptionSpot
            );
        }
        else if (autoWander)
        {
            StartCoroutine(WanderCustomer(movement));
        }
    }

    // Called by CustomerMovement.Finish().
    public void NPCFinished(CustomerMovement npc)
    {
        if (npc != null && activeCustomers.Remove(npc))
        {
            currentVisitors = Mathf.Max(0, currentVisitors - 1);
            UpdateVisitorsText();
        }
    }

    private void RemoveFinishedReferences()
    {
        activeCustomers.RemoveAll(customer => customer == null);
    }

    public int GetActiveCustomerCount()
    {
        RemoveFinishedReferences();
        return activeCustomers.Count;
    }

    private IEnumerator WanderCustomer(CustomerMovement customer)
    {
        while (customer != null)
        {
            if (!customer.IsMoving)
            {
                // If the customer is not currently moving, have them walk to a random tile.
                bool started = customer.WalkToRandomTile(null);

                if (!started)
                    yield return new WaitForSeconds(2f);
                else
                    yield return null;
            }
            else
            {
                yield return null;
            }
        }
    }

    private void UpdateVisitorsText()
    {
        if (visitorsText != null)
        {
            visitorsText.text = "" + currentVisitors;
        }
    }
}