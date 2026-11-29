using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ShiftGoods
{
    public sealed class PosterPortalAbility : ProductAbility
    {
        private const string SurfaceLayer = "Portal Surface";
        private const float FlashDuration = 0.45f;
        private const float TransferCooldown = 0.65f;
        private static readonly Quaternion HalfTurn = Quaternion.Euler(0f, 180f, 0f);
        private static readonly int ViewId = Shader.PropertyToID("_PortalView");
        private static readonly int ViewEnabledId = Shader.PropertyToID("_HasPortalView");
        private static readonly int FlashId = Shader.PropertyToID("_PortalFlash");

        [SerializeField] private PosterPortalAbility partner;
        [SerializeField] private PosterWallTrack wallTrack;
        [SerializeField] private float distanceAlongWall;
        [SerializeField, Min(0.3f)] private float heightAboveBottom = 1f;
        [SerializeField, Min(0.1f)] private float slideSpeed = 2.7f;

        private readonly Collider[] exitObstacles = new Collider[24];
        private Renderer portalSurface;
        private Material authoredMaterial;
        private Material displayMaterial;
        private RenderTexture viewTexture;
        private Camera viewCamera;
        private float flashRemaining;

        private void Start()
        {
            if (wallTrack)
            {
                Pose pose = wallTrack.Evaluate(ref distanceAlongWall, heightAboveBottom);
                Body.position = pose.position;
                Body.rotation = pose.rotation;
            }

            CreateView();
        }

        public override void Step(Vector3 movement, Ray aim, bool pressed, bool held)
        {
            if (PosterWallTrack.TrySlide(new Pose(Body.position, Body.rotation), movement, aim.direction,
                slideSpeed * Time.fixedDeltaTime, out Pose pose))
            {
                Body.MovePosition(pose.position);
                Body.MoveRotation(pose.rotation);
            }
        }

        private void CreateView()
        {
            portalSurface = transform.Find(SurfaceLayer)?.GetComponent<Renderer>();
            int surfaceLayer = LayerMask.NameToLayer(SurfaceLayer);
            if (!portalSurface || surfaceLayer < 0)
                return;

            authoredMaterial = portalSurface.sharedMaterial;
            if (!authoredMaterial || !authoredMaterial.HasProperty(ViewId))
                return;

            portalSurface.gameObject.layer = surfaceLayer;
            displayMaterial = new Material(authoredMaterial);
            portalSurface.sharedMaterial = displayMaterial;

            viewTexture = new RenderTexture(384, 276, 24, RenderTextureFormat.ARGB32)
            {
                name = name + " Portal View",
                wrapMode = TextureWrapMode.Clamp
            };
            displayMaterial.SetTexture(ViewId, viewTexture);

            var cameraObject = new GameObject("Portal View Camera");
            cameraObject.transform.SetParent(transform, false);
            viewCamera = cameraObject.AddComponent<Camera>();
            viewCamera.enabled = false;
            viewCamera.targetTexture = viewTexture;
            viewCamera.cullingMask = ~(1 << surfaceLayer);
            viewCamera.depth = -10f;
            viewCamera.nearClipPlane = 0.055f;
            viewCamera.farClipPlane = 32f;
            viewCamera.fieldOfView = 68f;
            viewCamera.clearFlags = CameraClearFlags.SolidColor;
            viewCamera.backgroundColor = new Color(0.035f, 0.02f, 0.07f);
            viewCamera.allowHDR = false;
            viewCamera.allowMSAA = false;

            UniversalAdditionalCameraData cameraData = viewCamera.GetUniversalAdditionalCameraData();
            cameraData.renderShadows = false;
            cameraData.requiresColorOption = CameraOverrideOption.Off;
            cameraData.requiresDepthOption = CameraOverrideOption.Off;
        }

        private void LateUpdate()
        {
            if (!viewCamera)
                return;

            bool linked = partner && partner.isActiveAndEnabled;
            viewCamera.enabled = linked;
            displayMaterial.SetFloat(ViewEnabledId, linked ? 1f : 0f);
            if (linked)
            {
                // Observe just beyond the exit so its supporting surface does not block the view.
                Transform exit = partner.transform;
                Vector3 normal = exit.forward;
                bool onFloor = normal.y > 0.65f;
                Vector3 look = onFloor ? exit.up + normal * 0.26f : normal + exit.up * 0.08f;
                Vector3 up = onFloor ? normal : exit.up;
                viewCamera.transform.SetPositionAndRotation(exit.position + normal * (onFloor ? 0.28f : 0.1f),
                    Quaternion.LookRotation(look, up));
            }

            displayMaterial.SetFloat(FlashId, flashRemaining / FlashDuration);
            flashRemaining = Mathf.Max(0f, flashRemaining - Time.deltaTime);
        }

        private void OnDisable()
        {
            if (viewCamera)
            {
                viewCamera.enabled = false;
                displayMaterial.SetFloat(ViewEnabledId, 0f);
            }
        }

        private void OnDestroy()
        {
            if (viewCamera)
            {
                viewCamera.targetTexture = null;
                Destroy(viewCamera.gameObject);
            }
            if (portalSurface && portalSurface.sharedMaterial == displayMaterial)
                portalSurface.sharedMaterial = authoredMaterial;
            if (displayMaterial)
                Destroy(displayMaterial);
            if (viewTexture)
            {
                viewTexture.Release();
                Destroy(viewTexture);
            }
        }

        private void OnTriggerEnter(Collider other) => TryTransfer(other);

        private void OnTriggerStay(Collider other) => TryTransfer(other);

        private void TryTransfer(Collider other)
        {
            Rigidbody enteringBody = other.attachedRigidbody;
            if (!isActiveAndEnabled || !partner || partner == this || !partner.isActiveAndEnabled ||
                !enteringBody || !enteringBody.TryGetComponent(out RollableProduct cargo) ||
                !cargo.CanBecomeDynamic || cargo.IsCarried || cargo.PortalCooldownUntil > Time.fixedTime)
                return;

            Vector3 front = partner.Body.rotation * Vector3.forward;
            Bounds bounds = cargo.GetSolidBounds();
            if (!FindExit(enteringBody, bounds, front, out Vector3 exitCenter) || !cargo.TryMakeDynamic())
                return;

            // Turn incoming velocity toward the destination's outward direction.
            Quaternion turn = partner.Body.rotation * HalfTurn * Quaternion.Inverse(Body.rotation);
            Vector3 velocity = turn * enteringBody.linearVelocity;
            velocity += front * Mathf.Max(0f, 0.9f - Vector3.Dot(velocity, front));
            if (front.y > 0.65f)
            {
                // Clear the floor opening before gravity brings the object back down.
                Vector3 tangent = Vector3.ProjectOnPlane(velocity, front);
                Vector3 launch = tangent.sqrMagnitude > 0.04f ? tangent.normalized : partner.Body.rotation * Vector3.up;
                velocity += launch * Mathf.Max(0f, 2.3f - tangent.magnitude);
            }

            cargo.PortalCooldownUntil = Time.fixedTime + TransferCooldown;
            enteringBody.position += exitCenter - bounds.center;
            enteringBody.linearVelocity = velocity;
            enteringBody.angularVelocity = turn * enteringBody.angularVelocity;
            enteringBody.WakeUp();
            flashRemaining = FlashDuration;
            partner.flashRemaining = FlashDuration;
        }

        private bool FindExit(Rigidbody cargo, Bounds bounds, Vector3 front, out Vector3 center)
        {
            Vector3 absoluteFront = new Vector3(Mathf.Abs(front.x), Mathf.Abs(front.y), Mathf.Abs(front.z));
            float clearance = Vector3.Dot(absoluteFront, bounds.extents) + 0.51f;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                center = partner.Body.position + front * (clearance + attempt * 0.24f);
                float halfHeight = bounds.extents.y;
                if (Physics.Raycast(center + Vector3.up * (halfHeight + 0.15f), Vector3.down,
                    out RaycastHit floor, halfHeight * 2f + 0.3f, ~0, QueryTriggerInteraction.Ignore) &&
                    floor.rigidbody != cargo && floor.normal.y > 0.5f)
                    center.y = Mathf.Max(center.y, floor.point.y + halfHeight + 0.02f);

                int count = Physics.OverlapBoxNonAlloc(center, bounds.extents, exitObstacles,
                    Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                bool blocked = count == exitObstacles.Length;
                for (int i = 0; i < count && !blocked; i++)
                    blocked = exitObstacles[i].attachedRigidbody != cargo;
                if (!blocked)
                    return true;
            }
            center = default;
            return false;
        }
    }
}
