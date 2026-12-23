
using UnityEngine;

[RequireComponent(typeof(CustomerMovement))]
public class CustomerVisualAnimator : MonoBehaviour
{
    [Header("Animation")]
    public float bobHeight = 0.035f;
    public float bobSpeed = 7f;
    public float idleBobAmount = 0.008f;
    public float directionSmoothSpeed = 10f;

    [Header("Sprites")]
    public Sprite defaultSprite;       // Facing down / toward camera
    public Sprite sideFacingSprite;    // Facing left or right
    public Sprite backFacingSprite;   // Facing up / away from camera

    [Header("Direction Settings")]
    [Tooltip("Higher values make side-facing sprites activate less often.")]
    public float horizontalDirectionRatio = 1.3f;

    [Tooltip("Prevents rapid switching near diagonal directions.")]
    [Range(0f, 0.5f)]
    public float directionHysteresis = 0.12f;

    [Tooltip("Enable if the side sprite artwork originally faces left.")]
    public bool sideSpriteFacesLeft = true;

    public bool invertFlipX = false;

    [Header("Optional Scale Animation")]
    public bool animateScale = true;
    public float scaleAmount = 0.015f;

    private CustomerMovement movement;
    private SpriteRenderer spriteRenderer;
    private Transform visualTransform;
    private Camera cachedCamera;

    private Vector3 initialPosition;
    private Vector3 initialScale;
    private float animationOffset;

    private bool initialized;
    private bool facingLeft;

    private enum FacingDirection
    {
        Down,
        Up,
        Side
    }

    private FacingDirection currentFacing = FacingDirection.Down;
    private FacingDirection targetFacing = FacingDirection.Down;

    private float currentHorizontalDirection;

    public void Initialize(
        SpriteRenderer renderer,
        Sprite normalSprite,
        Sprite sideSprite)
    {
        spriteRenderer = renderer != null
            ? renderer
            : GetComponentInChildren<SpriteRenderer>(true);

        if (spriteRenderer == null)
        {
            Debug.LogWarning(
                "CustomerVisualAnimator: SpriteRenderer missing.", this);
            return;
        }

        movement = GetComponent<CustomerMovement>();
        visualTransform = spriteRenderer.transform;
        cachedCamera = Camera.main;

        defaultSprite = normalSprite != null
            ? normalSprite
            : spriteRenderer.sprite;

        sideFacingSprite = sideSprite;

        initialPosition = visualTransform.localPosition;
        initialScale = visualTransform.localScale;
        animationOffset = Random.Range(0f, 100f);

        currentFacing = FacingDirection.Down;
        targetFacing = FacingDirection.Down;
        facingLeft = false;
        currentHorizontalDirection = 0f;

        spriteRenderer.sprite = defaultSprite;
        spriteRenderer.flipX = false;

        initialized = true;
    }

    private void Awake()
    {
        if (initialized)
            return;

        SpriteRenderer renderer =
            GetComponentInChildren<SpriteRenderer>(true);

        Initialize(
            renderer,
            renderer != null ? renderer.sprite : null,
            null
        );
    }

    private void LateUpdate()
    {
        if (!initialized || spriteRenderer == null ||
            visualTransform == null)
            return;

        if (movement == null)
            movement = GetComponent<CustomerMovement>();

        if (cachedCamera == null)
            cachedCamera = Camera.main;

        bool walking = movement != null && movement.IsMoving;

        if (walking)
            UpdateFacing(movement.MovementDirection);

        UpdateSprite();
        AnimateBobbing(walking);
        AnimateScale(walking);
    }

    private void UpdateFacing(Vector3 worldDirection)
    {
        if (worldDirection.sqrMagnitude < 0.00001f)
            return;

        Vector3 screenDirection = worldDirection;

        if (cachedCamera != null)
        {
            Vector3 origin =
                cachedCamera.WorldToScreenPoint(transform.position);

            Vector3 target =
                cachedCamera.WorldToScreenPoint(
                    transform.position + worldDirection);

            screenDirection = target - origin;
        }

        float horizontal = screenDirection.x;
        float vertical = screenDirection.y;

        float absHorizontal = Mathf.Abs(horizontal);
        float absVertical = Mathf.Abs(vertical);

        float ratio = absHorizontal /
                      Mathf.Max(0.0001f, absVertical);

        float enterSide =
            horizontalDirectionRatio + directionHysteresis;

        float exitSide =
            Mathf.Max(0.05f,
                horizontalDirectionRatio - directionHysteresis);

        if (currentFacing == FacingDirection.Side)
        {
            if (ratio < exitSide)
            {
                targetFacing = vertical >= 0f
                    ? FacingDirection.Up
                    : FacingDirection.Down;
            }
            else
            {
                targetFacing = FacingDirection.Side;
            }
        }
        else if (ratio > enterSide)
        {
            targetFacing = FacingDirection.Side;
        }
        else
        {
            targetFacing = vertical >= 0f
                ? FacingDirection.Up
                : FacingDirection.Down;
        }

        if (absHorizontal > 0.001f)
            facingLeft = horizontal < 0f;

        // Smooth the horizontal direction used for sprite flipping.
        float wantedDirection = facingLeft ? -1f : 1f;

        currentHorizontalDirection = Mathf.MoveTowards(
            currentHorizontalDirection,
            wantedDirection,
            directionSmoothSpeed * Time.deltaTime
        );

        // Avoid waiting for the sprite flip to finish before changing
        // the selected facing state.
        currentFacing = targetFacing;
    }

    private void UpdateSprite()
    {
        switch (currentFacing)
        {
            case FacingDirection.Up:
                if (backFacingSprite != null)
                    spriteRenderer.sprite = backFacingSprite;
                else
                    spriteRenderer.sprite = defaultSprite;

                spriteRenderer.flipX = false;
                break;

            case FacingDirection.Side:
                if (sideFacingSprite != null)
                {
                    spriteRenderer.sprite = sideFacingSprite;

                    bool flip =
                        currentHorizontalDirection < 0f;

                    if (sideSpriteFacesLeft)
                        flip = !flip;

                    if (invertFlipX)
                        flip = !flip;

                    if (visualTransform.lossyScale.x < 0f)
                        flip = !flip;

                    spriteRenderer.flipX = flip;
                }
                else
                {
                    spriteRenderer.sprite = defaultSprite;
                    spriteRenderer.flipX = false;
                }
                break;

            default:
                spriteRenderer.sprite = defaultSprite;
                spriteRenderer.flipX = false;
                break;
        }
    }

    private void AnimateBobbing(bool walking)
    {
        float amount = walking ? bobHeight : idleBobAmount;
        float speed = walking ? bobSpeed : bobSpeed * 0.5f;

        float bob = Mathf.Abs(
            Mathf.Sin((Time.time + animationOffset) * speed)
        ) * amount;

        Vector3 position = initialPosition;
        position.y += bob;

        visualTransform.localPosition = position;
    }

    private void AnimateScale(bool walking)
    {
        if (!animateScale)
            return;

        float amount = walking ? scaleAmount : scaleAmount * 0.3f;

        float pulse =
            Mathf.Sin((Time.time + animationOffset) * bobSpeed) * amount;

        Vector3 scale = initialScale;
        scale.y += pulse;

        visualTransform.localScale = scale;
    }
}
