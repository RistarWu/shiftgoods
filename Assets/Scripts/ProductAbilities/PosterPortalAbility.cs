using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ShiftGoods
{
    [DefaultExecutionOrder(110)]
    public sealed class PosterPortalAbility : ProductAbility
    {
        private const string SurfaceLayer = "Portal Surface";
        private const float FlashDuration = 0.45f;
        private const float TransferCooldown = 0.65f;
        private const float MinimumViewDistance = 0.04f;
        private const float FrameClipOffset = 0.015f;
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
        private Bounds apertureBounds;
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

            if (!portalSurface.TryGetComponent(out MeshFilter meshFilter) || !meshFilter.sharedMesh)
                return;

            apertureBounds = meshFilter.sharedMesh.bounds;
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
            viewCamera.depth = -10f;
            viewCamera.clearFlags = CameraClearFlags.SolidColor;
            viewCamera.backgroundColor = new Color(0.035f, 0.02f, 0.07f);
            viewCamera.allowHDR = false;
            viewCamera.allowMSAA = false;
            viewCamera.useOcclusionCulling = false;

            UniversalAdditionalCameraData cameraData = viewCamera.GetUniversalAdditionalCameraData();
            cameraData.renderShadows = false;
            cameraData.requiresColorOption = CameraOverrideOption.Off;
            cameraData.requiresDepthOption = CameraOverrideOption.Off;
        }

        private void LateUpdate()
        {
            if (!viewCamera)
                return;

            bool linked = PositionView(Camera.main);
            viewCamera.enabled = linked;
            displayMaterial.SetFloat(ViewEnabledId, linked ? 1f : 0f);

            displayMaterial.SetFloat(FlashId, flashRemaining / FlashDuration);
            flashRemaining = Mathf.Max(0f, flashRemaining - Time.deltaTime);
        }

        private bool PositionView(Camera viewer)
        {
            if (!viewer || !partner || !partner.isActiveAndEnabled || !partner.portalSurface)
                return false;

            Vector3 sourceCenter = portalSurface.transform.TransformPoint(apertureBounds.center);
            Vector3 sourceEye = transform.InverseTransformDirection(viewer.transform.position - sourceCenter);
            if (sourceEye.z <= MinimumViewDistance)
                return false;

            Vector2 sourceSize = ApertureHalfSize();
            Vector2 exitSize = partner.ApertureHalfSize();
            if (sourceSize.x <= 0.001f || sourceSize.y <= 0.001f || exitSize.x <= 0.001f || exitSize.y <= 0.001f)
                return false;

            Transform exit = partner.transform;
            Vector3 exitCenter = partner.portalSurface.transform.TransformPoint(partner.apertureBounds.center);
            float horizontalScale = exitSize.x / sourceSize.x;
            float verticalScale = exitSize.y / sourceSize.y;

            // Treat the two faces as one opening viewed from opposite sides of the frame.
            Vector3 exitEye = new Vector3(-sourceEye.x * horizontalScale, sourceEye.y * verticalScale,
                -sourceEye.z * horizontalScale);
            viewCamera.transform.SetPositionAndRotation(exitCenter + exit.TransformDirection(exitEye), exit.rotation);
            viewCamera.cullingMask = viewer.cullingMask & ~(1 << portalSurface.gameObject.layer);

            // Start just past the exit so its supporting wall or floor stays outside the view.
            float depth = -exitEye.z;
            float near = depth + FrameClipOffset;
            float far = near + viewer.farClipPlane;
            float scale = near / depth;
            viewCamera.nearClipPlane = near;
            viewCamera.farClipPlane = far;
            viewCamera.projectionMatrix = Matrix4x4.Frustum(
                (-exitSize.x - exitEye.x) * scale, (exitSize.x - exitEye.x) * scale,
                (-exitSize.y - exitEye.y) * scale, (exitSize.y - exitEye.y) * scale, near, far);
            return true;
        }

        private Vector2 ApertureHalfSize()
        {
            Transform aperture = portalSurface.transform;
            return new Vector2(
                aperture.TransformVector(Vector3.right * apertureBounds.extents.x).magnitude,
                aperture.TransformVector(Vector3.up * apertureBounds.extents.y).magnitude);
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
            if (!isActiveAndEnabled || !partner || partner == this || !partner.isActiveAndEnabled)
                return;

            if (other is CharacterController && other.TryGetComponent(out PossessionController player))
            {
                var exit = new Pose(partner.Body.position, partner.Body.rotation);
                var opening = partner.GetComponent<BoxCollider>();
                if (opening && player.TryUsePortal(exit, opening.bounds, TurnToPartner(), TransferCooldown))
                    FlashPair();
                return;
            }

            Rigidbody enteringBody = other.attachedRigidbody;
            if (!enteringBody || !enteringBody.TryGetComponent(out RollableProduct cargo) ||
                !cargo.CanBecomeDynamic || cargo.IsCarried || cargo.PortalCooldownUntil > Time.fixedTime)
                return;

            Vector3 front = partner.Body.rotation * Vector3.forward;
            Bounds bounds = cargo.GetSolidBounds();
            if (!FindExit(enteringBody, bounds, front, out Vector3 exitCenter) || !cargo.TryMakeDynamic())
                return;

            // Turn incoming velocity toward the destination's outward direction.
            Quaternion turn = TurnToPartner();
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
            FlashPair();
        }

        private Quaternion TurnToPartner() => partner.Body.rotation * HalfTurn * Quaternion.Inverse(Body.rotation);

        private void FlashPair()
        {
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
