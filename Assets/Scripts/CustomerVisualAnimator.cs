using UnityEngine;

[RequireComponent(typeof(CustomerMovement))]
public class CustomerVisualAnimator : MonoBehaviour
{
    [Header("Animation")]
    public float bobHeight = 0.035f;
    public float bobSpeed = 8f;
    public float idleBobAmount = 0.01f;

    [Header("Sprites")]
    public Sprite defaultSprite;
    public Sprite sideFacingSprite;

    [Tooltip("Screen-horizontal movement must exceed this fraction of vertical movement to switch to side sprite.")]
    public float horizontalDirectionRatio = 1.5f;

    [Tooltip("Hysteresis margin to stop rapid sprite switching near diagonal movement.")]
    [Range(0f, 0.5f)]
    public float directionHysteresis = 0.15f;

    [Tooltip("Enable if the side sprite's original artwork faces left.")]
    public bool sideSpriteFacesLeft;

    [Tooltip("Flip this if left/right facing still looks reversed.")]
    public bool invertFlipX;

    [Header("Optional Scale Animation")]
    public bool animateScale = true;
    public float scaleAmount = 0.025f;

    private CustomerMovement movement;
    private SpriteRenderer spriteRenderer;
    private Transform visualTransform;
    private Camera cachedCamera;

    private Vector3 initialPosition;
    private Vector3 initialScale;
    private float animationOffset;

    private bool initialized;
    private bool isSideFacing;
    private bool facingLeft;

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
            Debug.LogWarning("CustomerVisualAnimator: SpriteRenderer missing.", this);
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

        isSideFacing = false;
        facingLeft = false;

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
        if (!initialized || spriteRenderer == null || visualTransform == null)
            return;

        if (movement == null)
            movement = GetComponent<CustomerMovement>();

        if (cachedCamera == null)
            cachedCamera = Camera.main;

        bool walking = movement != null && movement.IsMoving;

        if (walking)
            UpdateFacing(movement.MovementDirection);

        if (isSideFacing && sideFacingSprite != null)
        {
            spriteRenderer.sprite = sideFacingSprite;

            bool flip = sideSpriteFacesLeft ? !facingLeft : facingLeft;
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

        AnimateBobbing(walking);
        AnimateScale(walking);
    }

    private void UpdateFacing(Vector3 worldDirection)
    {
        if (worldDirection.sqrMagnitude < 0.00001f)
            return;

        Vector3 screenDirection;

        if (cachedCamera != null)
        {
            Vector3 screenOrigin =
                cachedCamera.WorldToScreenPoint(transform.position);

            Vector3 screenTarget =
                cachedCamera.WorldToScreenPoint(transform.position + worldDirection);

            screenDirection = screenTarget - screenOrigin;
        }
        else
        {
            screenDirection = worldDirection;
        }

        float horizontal = Mathf.Abs(screenDirection.x);
        float vertical = Mathf.Max(0.0001f, Mathf.Abs(screenDirection.y));
        float ratio = horizontal / vertical;

        float baseRatio = Mathf.Max(0.05f, horizontalDirectionRatio);
        float enterSide = baseRatio + directionHysteresis;
        float exitSide = Mathf.Max(0.05f, baseRatio - directionHysteresis);

        if (sideFacingSprite == null)
        {
            isSideFacing = false;
        }
        else if (!isSideFacing && ratio >= enterSide)
        {
            isSideFacing = true;
        }
        else if (isSideFacing && ratio <= exitSide)
        {
            isSideFacing = false;
        }

        if (horizontal > 0.001f)
        {
            facingLeft = screenDirection.x < 0f;
        }
    }

    private void AnimateBobbing(bool walking)
    {
        float amount = walking ? bobHeight : idleBobAmount;
        float speed = walking ? bobSpeed : bobSpeed * 0.5f;

        float bob =
            Mathf.Abs(Mathf.Sin((Time.time + animationOffset) * speed)) * amount;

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