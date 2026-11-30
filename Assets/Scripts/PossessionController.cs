using UnityEngine;

namespace ShiftGoods
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterController))]
    public sealed class PossessionController : MonoBehaviour
    {
        [SerializeField] private Camera view;
        [SerializeField, Min(0.1f)]
        [Tooltip("Maximum distance from the controlled object's center to a product's collider.")]
        private float possessRange = 6f;
        [SerializeField, Min(0.1f)] private float walkSpeed = 4.5f;
        [SerializeField, Min(0.1f)] private float cameraDistance = 4.2f;
        [SerializeField, Min(0f)] private float cameraHeight = 1.05f;
        [SerializeField] private LayerMask cameraObstacles;
        [SerializeField, Min(0.01f)] private float cameraClearance = 0.11f;
        [SerializeField, Min(0.1f)] private float mouseSensitivity = 2.2f;
        [SerializeField] private float startingPitch = 15f;
        [SerializeField, Min(0f)]
        [Tooltip("Seconds used to smoothly rotate the avatar toward its movement direction.")]
        private float turnSmoothTime = 0.08f;
        [SerializeField, Min(0.01f)]
        [Tooltip("Seconds used to smooth the Lean animator value.")]
        private float leanSmoothTime = 0.12f;
        [SerializeField, Min(1f)]
        [Tooltip("Turn angle that maps to a Lean value of +/-1.")]
        private float leanAngle = 90f;
        [SerializeField] private Animator Palyer;
        [Header("附身特效")]
        [SerializeField]
        [Tooltip("Effect prefab spawned at the product when the player shifts into it.")]
        private GameObject possessEffect;
        [SerializeField, Min(0.1f)]
        [Tooltip("Seconds the possession effect stays visible.")]
        private float possessEffectDuration = 1f;
        [SerializeField, Min(0.01f)]
        [Tooltip("Product size (largest bounds edge) that maps to an effect scale of 1.")]
        private float possessEffectReferenceSize = 1f;
        [SerializeField, Min(0.01f)]
        [Tooltip("Lower clamp for the effect scale so tiny products still read clearly.")]
        private float possessEffectMinScale = 0.3f;
        [SerializeField, Min(0.01f)]
        [Tooltip("Upper clamp for the effect scale so large products do not flood the view.")]
        private float possessEffectMaxScale = 2f;

        private static readonly int MoveParameter = Animator.StringToHash("Move");
        private static readonly int LeanParameter = Animator.StringToHash("Lean");

        private readonly RaycastHit[] exitFloorHits = new RaycastHit[24];
        private Collider[] overlapBuffer = new Collider[32];
        private CharacterController avatar;
        private Renderer[] avatarRenderers;
        private RollableProduct possessed;
        private RollableProduct highlightedProduct;
        private Vector3 movement;
        private float verticalMovement;
        private float portalCooldownUntil;
        private float yaw;
        private float pitch;
        private float cameraArmLength;
        private int ignoreLookThroughFrame;
        private bool abilityPressed;
        private bool abilityHeld;
        private bool waitForAbilityRelease;
        private bool moving;
        private bool hasMoveParameter;
        private AnimatorControllerParameterType moveParameterType = AnimatorControllerParameterType.Float;
        private bool hasLeanParameter;
        private float turnVelocity;
        private float lean;
        private float leanVelocity;

        private Ray AbilityAim => view.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));

        private Vector3 ControlCenter => possessed != null
            ? possessed.Center
            : transform.TransformPoint(avatar.center);

        private void Awake()
        {
            avatar = GetComponent<CharacterController>();
            avatarRenderers = GetComponentsInChildren<Renderer>();
            pitch = startingPitch;
            cameraArmLength = cameraDistance;
            yaw = view.transform.eulerAngles.y;
            CacheAnimatorParameters();
        }

        private void OnEnable()
        {
            if (possessed != null)
                possessed.IsControlled = true;

            LockCursor();
        }

        private void OnDisable()
        {
            SetHighlightedProduct(null);
            EndProductControl();
            SetMoving(false);
            lean = 0f;
            leanVelocity = 0f;
            turnVelocity = 0f;
            if (Palyer != null && hasLeanParameter)
                Palyer.SetFloat(LeanParameter, 0f);
            UnlockCursor();
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
                UnlockCursor();
            if (Input.GetMouseButtonDown(0) && Cursor.lockState != CursorLockMode.Locked)
            {
                LockCursor();
                waitForAbilityRelease = true;
            }

            if (!Input.GetMouseButton(0))
                waitForAbilityRelease = false;

            movement = Vector3.zero;
            verticalMovement = 0f;
            abilityHeld = false;
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                if (!waitForAbilityRelease)
                {
                    abilityPressed |= Input.GetMouseButtonDown(0);
                    abilityHeld = Input.GetMouseButton(0);
                }

                if (Time.frameCount > ignoreLookThroughFrame)
                {
                    yaw += Input.GetAxisRaw("Mouse X") * mouseSensitivity;
                    pitch = Mathf.Clamp(pitch - Input.GetAxisRaw("Mouse Y") * mouseSensitivity, -30f, 68f);
                }

                float x = (Input.GetKey(KeyCode.D) ? 1f : 0f) - (Input.GetKey(KeyCode.A) ? 1f : 0f);
                float z = (Input.GetKey(KeyCode.W) ? 1f : 0f) - (Input.GetKey(KeyCode.S) ? 1f : 0f);
                movement = Quaternion.Euler(0f, yaw, 0f) * Vector3.ClampMagnitude(new Vector3(x, 0f, z), 1f);
                bool descend = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
                verticalMovement = (Input.GetKey(KeyCode.Space) ? 1f : 0f) - (descend ? 1f : 0f);
            }

            if (Cursor.lockState != CursorLockMode.Locked)
                abilityPressed = false;

            if (possessed == null)
            {
                // A removed product returns control to the capsule at its previous location.
                if (!avatar.enabled)
                    SetAvatarVisible(true);

                avatar.SimpleMove(movement * walkSpeed);
                UpdateFacingAndLean();
            }
            else
            {
                UpdateLean(0f);
            }

            SetMoving(possessed == null && movement.sqrMagnitude > 0.0001f);
        }

        private void FixedUpdate()
        {
            if (possessed != null)
            {
                ProductAbility ability = possessed.Ability;
                if (ability != null && ability.isActiveAndEnabled)
                {
                    Vector3 input = movement;
                    if (ability.UsesVerticalInput)
                        input.y = verticalMovement;
                    ability.Step(input, AbilityAim, abilityPressed, abilityHeld);
                }
                else
                    possessed.Roll(movement);
            }

            abilityPressed = false;
        }

        private void LateUpdate()
        {
            UpdatePossessionTarget();

            if (Cursor.lockState == CursorLockMode.Locked)
            {
                bool changed = false;
                if (Input.GetKeyDown(KeyCode.Q) && possessed != null)
                    changed = TryLeaveProduct();
                else if (Input.GetKeyDown(KeyCode.LeftShift) || Input.GetKeyDown(KeyCode.RightShift))
                    changed = TryPossessHighlightedProduct();

                if (changed)
                    UpdatePossessionTarget();
            }

            UpdateView();
            if (possessed != null && possessed.Ability != null && possessed.Ability.isActiveAndEnabled)
                possessed.Ability.Preview(AbilityAim);
        }

        private bool TryPossessHighlightedProduct()
        {
            if (highlightedProduct == null || highlightedProduct.IsCarried)
                return false;

            EndProductControl();
            possessed = highlightedProduct;
            possessed.TryMakeDynamic();
            possessed.IsControlled = true;
            SetAvatarVisible(false);
            PlayPossessionEffect(possessed);
            return true;
        }

        private void PlayPossessionEffect(RollableProduct product)
        {
            if (possessEffect == null)
                return;

            // The effect is authored around a unit-sized character, so scale it to the
            // possessed product's largest bounds edge while keeping extremes readable.
            Bounds bounds = product.GetSolidBounds();
            float size = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
            float maxScale = Mathf.Max(possessEffectMinScale, possessEffectMaxScale);
            float scale = Mathf.Clamp(size / possessEffectReferenceSize, possessEffectMinScale, maxScale);

            Vector3 position = new Vector3(bounds.center.x, bounds.min.y + 0.01f, bounds.center.z);
            GameObject effect = Instantiate(possessEffect, position, Quaternion.identity);
            effect.transform.localScale = Vector3.one * scale;

            // Some effect prefabs keep their systems on child objects.
            foreach (ParticleSystem system in effect.GetComponentsInChildren<ParticleSystem>())
                system.Play(true);

            Destroy(effect, possessEffectDuration);
        }

        private void EndProductControl()
        {
            if (possessed != null)
            {
                possessed.IsControlled = false;
                if (possessed.Ability != null)
                    possessed.Ability.StopUsing();
            }

            abilityPressed = false;
            abilityHeld = false;
            waitForAbilityRelease = Input.GetMouseButton(0);
        }

        private void UpdateView()
        {
            float lookPitch = pitch;
            if (possessed != null && possessed.Ability is PosterPortalAbility)
            {
                Vector3 outward = possessed.transform.forward;
                if (outward.y < 0.7f)
                {
                    float towardPoster = Mathf.Atan2(-outward.x, -outward.z) * Mathf.Rad2Deg;
                    yaw = towardPoster + Mathf.Clamp(Mathf.DeltaAngle(towardPoster, yaw), -65f, 65f);
                }
                else
                {
                    lookPitch = Mathf.Max(pitch, 32f);
                }
            }

            Quaternion rotation = Quaternion.Euler(lookPitch, yaw, 0f);
            Vector3 anchor = ControlCenter + Vector3.up * cameraHeight;
            Vector3 backward = rotation * Vector3.back;
            float desiredLength = cameraDistance;
            if (Physics.SphereCast(anchor, cameraClearance, backward, out RaycastHit obstruction,
                    cameraDistance, cameraObstacles, QueryTriggerInteraction.Ignore))
                desiredLength = Mathf.Max(0f, obstruction.distance - 0.025f);
            if (Physics.Raycast(anchor, backward, out RaycastHit surface, desiredLength,
                    cameraObstacles, QueryTriggerInteraction.Ignore))
                desiredLength = Mathf.Max(0f, surface.distance - cameraClearance);

            // Retract immediately at a wall and ease back out once there is room.
            cameraArmLength = Mathf.Min(desiredLength,
                Mathf.MoveTowards(cameraArmLength, desiredLength, 6f * Time.deltaTime));
            view.transform.SetPositionAndRotation(anchor + backward * cameraArmLength, rotation);
        }

        private void UpdatePossessionTarget()
        {
            Vector3 center = ControlCenter;
            float closestDistance = possessRange * possessRange;
            RollableProduct closest = null;
            CartAbility cart = possessed != null ? possessed.Ability as CartAbility : null;
            if (cart != null && !cart.isActiveAndEnabled)
                cart = null;

            int count = Physics.OverlapSphereNonAlloc(center, possessRange, overlapBuffer, ~0, QueryTriggerInteraction.Ignore);
            while (count == overlapBuffer.Length)
            {
                System.Array.Resize(ref overlapBuffer, overlapBuffer.Length * 2);
                count = Physics.OverlapSphereNonAlloc(center, possessRange, overlapBuffer, ~0, QueryTriggerInteraction.Ignore);
            }

            for (int i = 0; i < count; i++)
            {
                Collider hit = overlapBuffer[i];
                Rigidbody body = hit.attachedRigidbody;
                if (body == null || !body.TryGetComponent(out RollableProduct product)
                    || product == possessed || product.IsCarried || !product.isActiveAndEnabled)
                    continue;

                float distance = (hit.ClosestPoint(center) - center).sqrMagnitude;
                if (distance < closestDistance
                    || (distance == closestDistance && (closest == null || product == highlightedProduct)))
                {
                    if (cart != null && !cart.CanLoad(product))
                        continue;
                    closestDistance = distance;
                    closest = product;
                }
            }

            SetHighlightedProduct(closest);
            if (cart != null)
                cart.SetLoadTarget(closest);
        }

        private void SetHighlightedProduct(RollableProduct product)
        {
            if (highlightedProduct != product && highlightedProduct != null)
                highlightedProduct.SetHighlighted(false);

            highlightedProduct = product;
            if (highlightedProduct != null)
                highlightedProduct.SetHighlighted(true);
        }

        private bool TryLeaveProduct()
        {
            Bounds bounds = possessed.GetSolidBounds();
            float nearYaw = yaw + 180f;

            // Try the camera-facing side first, then other sides if blocked.
            for (int side = 0; side < 8; side++)
            {
                Vector3 direction = Quaternion.Euler(0f, nearYaw + 45f * side, 0f) * Vector3.forward;
                float clearance = Mathf.Abs(direction.x) * bounds.extents.x
                    + Mathf.Abs(direction.z) * bounds.extents.z + avatar.radius * 1.55f;
                Vector3 start = bounds.center + direction * clearance;
                start.y = bounds.max.y + 1f;

                if (!TryFindExitFloor(new Ray(start, Vector3.down), bounds.size.y + 3f, out RaycastHit floor, possessed.Body)
                    || Vector3.Angle(Vector3.up, floor.normal) > avatar.slopeLimit)
                    continue;

                Vector3 position = floor.point + Vector3.up * 0.06f;
                if (AvatarWouldOverlap(position))
                    continue;

                ReturnToAvatar(position);
                return true;
            }

            return false;
        }

        internal bool TryUsePortal(Pose exit, Bounds opening, Quaternion turn, float cooldown)
        {
            if (!isActiveAndEnabled || possessed != null || !avatar.enabled || Time.fixedTime < portalCooldownUntil)
                return false;

            Vector3 normal = exit.rotation * Vector3.forward;
            bool floorPortal = normal.y > 0.65f;
            Vector3 cameraForward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            Vector3 cameraHeading = Vector3.ProjectOnPlane(turn * cameraForward, Vector3.up);
            Vector3 preferred = floorPortal ? cameraHeading : Vector3.ProjectOnPlane(normal, Vector3.up);
            if (preferred.sqrMagnitude < 0.01f)
                preferred = Vector3.ProjectOnPlane(exit.rotation * Vector3.up, Vector3.up);
            preferred.Normalize();

            Bounds avatarBounds = avatar.bounds;
            float footOffset = transform.position.y - avatarBounds.min.y;
            float radius = Mathf.Max(avatarBounds.extents.x, avatarBounds.extents.z);
            int directions = floorPortal ? 8 : 5;
            for (int side = 0; side < directions; side++)
            {
                // Search around a floor opening, or within the space in front of a wall opening.
                int angleStep = side % 2 == 0 ? -side / 2 : (side + 1) / 2;
                Vector3 direction = Quaternion.Euler(0f, angleStep * (floorPortal ? 45f : 30f), 0f) * preferred;
                float edge = Mathf.Abs(direction.x) * opening.extents.x + Mathf.Abs(direction.z) * opening.extents.z;
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    Vector3 position = opening.center + direction * (edge + radius + 0.08f + attempt * 0.25f);
                    position.y = exit.position.y + footOffset + (floorPortal ? 0.04f : -avatarBounds.extents.y);
                    var groundProbe = new Ray(position + Vector3.up * (avatarBounds.size.y + 0.08f), Vector3.down);
                    if (TryFindExitFloor(groundProbe, avatarBounds.size.y + 0.48f, out RaycastHit floor) &&
                        Vector3.Angle(Vector3.up, floor.normal) <= avatar.slopeLimit)
                        position.y = Mathf.Max(position.y, floor.point.y + footOffset + 0.04f);
                    if (AvatarWouldOverlap(position))
                        continue;

                    Vector3 facing = Vector3.ProjectOnPlane(turn * transform.forward, Vector3.up);
                    if (facing.sqrMagnitude < 0.01f)
                        facing = direction;
                    if (cameraHeading.sqrMagnitude < 0.01f)
                        cameraHeading = direction;

                    portalCooldownUntil = Time.fixedTime + cooldown;
                    avatar.enabled = false;
                    transform.SetPositionAndRotation(position, Quaternion.LookRotation(facing, Vector3.up));
                    avatar.enabled = true;
                    yaw = Mathf.Atan2(cameraHeading.x, cameraHeading.z) * Mathf.Rad2Deg;
                    cameraArmLength = cameraDistance;
                    turnVelocity = 0f;
                    return true;
                }
            }

            return false;
        }

        internal void EjectFromCheckout(RollableProduct product, Transform[] releasePoints)
        {
            if (possessed != product)
                return;

            foreach (Transform releasePoint in releasePoints)
            {
                if (releasePoint == null)
                    continue;

                Vector3 position = releasePoint.position + Vector3.up * 0.18f;
                if (!AvatarWouldOverlap(position))
                {
                    ReturnToAvatar(position);
                    return;
                }
            }

            if (!TryLeaveProduct())
                ReturnToAvatar(transform.position);
        }

        private bool AvatarWouldOverlap(Vector3 position)
        {
            float radius = Mathf.Max(0.05f, avatar.radius - avatar.skinWidth);
            float halfHeight = Mathf.Max(0f, avatar.height * 0.5f - radius);
            Vector3 center = position + avatar.center;
            Vector3 vertical = Vector3.up * halfHeight;
            int count = Physics.OverlapCapsuleNonAlloc(center - vertical, center + vertical, radius, overlapBuffer,
                ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (overlapBuffer[i] != avatar)
                    return true;
            }
            return count == overlapBuffer.Length;
        }

        private void ReturnToAvatar(Vector3 position)
        {
            transform.position = position;
            EndProductControl();
            possessed = null;
            SetAvatarVisible(true);
        }

        private bool TryFindExitFloor(Ray ray, float distance, out RaycastHit closest, Rigidbody ignoredBody = null)
        {
            int count = Physics.RaycastNonAlloc(ray, exitFloorHits, distance, ~0, QueryTriggerInteraction.Ignore);
            RaycastHit[] hits = exitFloorHits;
            if (count == hits.Length)
            {
                hits = Physics.RaycastAll(ray, distance, ~0, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }

            closest = default;
            float nearestDistance = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.collider == avatar || (ignoredBody && hit.rigidbody == ignoredBody))
                    continue;

                if (hit.distance < nearestDistance)
                {
                    closest = hit;
                    nearestDistance = hit.distance;
                }
            }

            return closest.collider != null;
        }

        private void CacheAnimatorParameters()
        {
            if (Palyer == null)
                return;

            foreach (AnimatorControllerParameter parameter in Palyer.parameters)
            {
                if (parameter.nameHash == MoveParameter)
                {
                    hasMoveParameter = true;
                    moveParameterType = parameter.type;
                }
                else if (parameter.nameHash == LeanParameter)
                    hasLeanParameter = parameter.type == AnimatorControllerParameterType.Float;
            }

            if (!hasMoveParameter)
                Debug.LogWarning("Animator parameter 'Move' is missing; movement animation is disabled.", this);
            if (!hasLeanParameter)
                Debug.LogWarning("Animator parameter 'Lean' (Float) is missing; leaning is disabled.", this);
        }

        private void UpdateFacingAndLean()
        {
            if (movement.sqrMagnitude <= 0.0001f)
            {
                UpdateLean(0f);
                return;
            }

            float targetYaw = Mathf.Atan2(movement.x, movement.z) * Mathf.Rad2Deg;
            float currentYaw = transform.eulerAngles.y;
            float yawDelta = Mathf.DeltaAngle(currentYaw, targetYaw);

            float newYaw = Mathf.SmoothDampAngle(currentYaw, targetYaw,
                ref turnVelocity, turnSmoothTime);
            transform.rotation = Quaternion.Euler(0f, newYaw, 0f);

            UpdateLean(Mathf.Clamp(yawDelta / leanAngle, -1f, 1f));
        }

        private void UpdateLean(float target)
        {
            lean = Mathf.SmoothDamp(lean, target, ref leanVelocity, leanSmoothTime);
            if (Palyer != null && hasLeanParameter)
                Palyer.SetFloat(LeanParameter, lean);
        }

        private void SetMoving(bool value)
        {
            if (value == moving)
                return;

            moving = value;
            if (Palyer == null || !hasMoveParameter)
                return;

            switch (moveParameterType)
            {
                case AnimatorControllerParameterType.Int:
                    Palyer.SetInteger(MoveParameter, moving ? 1 : 0);
                    break;
                case AnimatorControllerParameterType.Bool:
                    Palyer.SetBool(MoveParameter, moving);
                    break;
                default:
                    Palyer.SetFloat(MoveParameter, moving ? 1f : 0f);
                    break;
            }
        }

        private void SetAvatarVisible(bool visible)
        {
            avatar.enabled = visible;
            foreach (Renderer avatarRenderer in avatarRenderers)
                avatarRenderer.enabled = visible;
        }

        private void LockCursor()
        {
            // Locking can warp the pointer and produce a one-frame mouse delta.
            ignoreLookThroughFrame = Time.frameCount + 1;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        private static void UnlockCursor()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }
}
