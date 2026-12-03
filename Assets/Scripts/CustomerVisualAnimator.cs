
using UnityEngine;

public class CustomerVisualAnimator : MonoBehaviour
{
    [Header("Animation Settings")]
    public float bobHeight = 0.035f;
    public float bobSpeed = 8f;
    public float idleBobAmount = 0.01f;

    [Header("Directional Sprites")]
    public Sprite defaultSprite;
    public Sprite sideFacingSprite;

    [Tooltip("Use the side sprite when screen-horizontal movement is dominant.")]
    public float directionThreshold = 0.01f;

    [Header("Optional Scale Animation")]
    public bool animateScale = true;
    public float scaleAmount = 0.025f;

    private SpriteRenderer spriteRenderer;
    private Transform visualTransform;

    private Vector3 initialPosition;
    private Vector3 initialScale;
    private Vector3 previousScreenPosition;

    private float animationOffset;
    private bool initialized;
    private bool isSideFacing;

    public void Initialize(
        SpriteRenderer renderer,
        Sprite normalSprite,
        Sprite sideSprite)
    {
        spriteRenderer = renderer;

        if (spriteRenderer == null)
            spriteRenderer = GetComponentInChildren<SpriteRenderer>(true);

        if (spriteRenderer == null)
        {
            Debug.LogWarning(
                "CustomerVisualAnimator needs a SpriteRenderer.", this);
            return;
        }

        visualTransform = spriteRenderer.transform;

        defaultSprite = normalSprite != null
            ? normalSprite
            : spriteRenderer.sprite;

        sideFacingSprite = sideSprite;

        initialPosition = visualTransform.localPosition;
        initialScale = visualTransform.localScale;

        previousScreenPosition = GetScreenPosition();
        animationOffset = Random.Range(0f, 100f);

        spriteRenderer.sprite = defaultSprite;
        spriteRenderer.flipX = false;

        initialized = true;
    }

    private void Awake()
    {
        if (!initialized)
        {
            SpriteRenderer renderer =
                GetComponentInChildren<SpriteRenderer>(true);

            Initialize(
                renderer,
                renderer != null ? renderer.sprite : null,
                null);
        }
    }

    private Vector3 GetScreenPosition()
    {
        Camera cam = Camera.main;

        if (cam != null)
            return cam.WorldToScreenPoint(transform.position);

        return transform.position;
    }

    private void LateUpdate()
    {
        if (!initialized ||
            spriteRenderer == null ||
            visualTransform == null)
            return;

        Vector3 currentScreenPosition = GetScreenPosition();
        Vector3 screenMovement =
            currentScreenPosition - previousScreenPosition;

        previousScreenPosition = currentScreenPosition;

        bool isWalking =
            screenMovement.magnitude > directionThreshold;

        if (isWalking)
        {
            // Screen-horizontal movement uses the side-facing sprite.
            if (Mathf.Abs(screenMovement.x) >
                Mathf.Abs(screenMovement.y))
            {
                isSideFacing = sideFacingSprite != null;
                spriteRenderer.flipX = screenMovement.x < 0f;
            }
            else
            {
                isSideFacing = false;
                spriteRenderer.flipX = false;
            }
        }

        spriteRenderer.sprite =
            isSideFacing && sideFacingSprite != null
                ? sideFacingSprite
                : defaultSprite;

        AnimateBobbing(isWalking);
        AnimateScale(isWalking);
    }

    private void AnimateBobbing(bool isWalking)
    {
        float amount = isWalking ? bobHeight : idleBobAmount;
        float speed = isWalking ? bobSpeed : bobSpeed * 0.5f;

        float bob = Mathf.Abs(
            Mathf.Sin((Time.time + animationOffset) * speed)
        ) * amount;

        Vector3 position = initialPosition;
        position.y += bob;

        visualTransform.localPosition = position;
    }

    private void AnimateScale(bool isWalking)
    {
        if (!animateScale)
            return;

        float amount = isWalking
            ? scaleAmount
            : scaleAmount * 0.3f;

        float pulse = Mathf.Sin(
            (Time.time + animationOffset) * bobSpeed
        ) * amount;

        Vector3 scale = initialScale;
        scale.y += pulse;

        visualTransform.localScale = scale;
    }
}
