using UnityEngine;

namespace ShiftGoods
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider))]
    public sealed class CheckoutZone : MonoBehaviour
    {
        [SerializeField] private PossessionController player;
        [SerializeField] private Transform[] releasePoints = System.Array.Empty<Transform>();
        [SerializeField] private TextMesh totalLabel;
        [SerializeField] private TextMesh awardLabel;
        [SerializeField] private GameObject singleScoreEffect;
        [SerializeField] private GameObject multiScoreEffect;
        [SerializeField, Min(0f)] private float effectHeight = 0.05f;
        [SerializeField, Min(0.01f)] private float effectScale = 0.4f;

        private BoxCollider volume;
        private float hideAwardAt;
        private int pendingScoreHits;

        public int Score { get; private set; }

        private void Awake()
        {
            volume = GetComponent<BoxCollider>();
            volume.isTrigger = true;
            if (player == null)
                player = FindFirstObjectByType<PossessionController>();
            RefreshScore();
        }

        private void OnTriggerEnter(Collider other)
        {
            TryCollect(other);
        }

        private void OnTriggerStay(Collider other)
        {
            // A collider can cross the edge before the product's center reaches the zone.
            TryCollect(other);
        }

        private void Update()
        {
            if (awardLabel != null && hideAwardAt > 0f && Time.time >= hideAwardAt)
            {
                awardLabel.text = string.Empty;
                hideAwardAt = 0f;
            }
        }

        private void LateUpdate()
        {
            if (pendingScoreHits <= 0)
                return;

            int hits = pendingScoreHits;
            pendingScoreHits = 0;
            PlayScoreEffect(hits > 1);
        }

        private void TryCollect(Collider other)
        {
            Rigidbody body = other.attachedRigidbody;
            if (!isActiveAndEnabled || other.isTrigger || body == null
                || !body.TryGetComponent(out RollableProduct product) || !product.isActiveAndEnabled
                || product.CheckoutPoints <= 0)
                return;

            Vector3 local = volume.transform.InverseTransformPoint(body.worldCenterOfMass) - volume.center;
            Vector3 halfSize = volume.size * 0.5f;
            if (Mathf.Abs(local.x) > halfSize.x || Mathf.Abs(local.y) > halfSize.y || Mathf.Abs(local.z) > halfSize.z)
                return;

            int points = product.CheckoutPoints;
            if (player != null)
                player.EjectFromCheckout(product, releasePoints);

            // Remove the sold product from the simulation immediately so it cannot score twice.
            product.gameObject.SetActive(false);
            Destroy(product.gameObject);
            Score += points;
            RefreshScore();
            pendingScoreHits++;
            MUSIC.PlayCheckoutSound();
            if (awardLabel != null)
            {
                awardLabel.text = $"+{points}";
                hideAwardAt = Time.time + 1.2f;
            }
        }

        private void PlayScoreEffect(bool multi)
        {
            GameObject prefab = multi ? multiScoreEffect : singleScoreEffect;
            if (prefab == null)
                return;

            Vector3 position = EffectPosition();
            Quaternion rotation = FacePlayer(position);
            GameObject fx = Instantiate(prefab, position, rotation);
            fx.transform.localScale = Vector3.one * effectScale;
        }

        private Vector3 EffectPosition()
        {
            Bounds bounds = volume.bounds;
            return new Vector3(bounds.center.x, bounds.min.y + effectHeight, bounds.center.z);
        }

        private Quaternion FacePlayer(Vector3 effectPosition)
        {
            Transform viewer = null;
            if (player != null)
            {
                Camera view = player.GetComponentInChildren<Camera>();
                if (view != null)
                    viewer = view.transform;
                else
                    viewer = player.transform;
            }
            if (viewer == null && Camera.main != null)
                viewer = Camera.main.transform;
            if (viewer == null)
                return Quaternion.identity;

            Vector3 flat = viewer.position - effectPosition;
            flat.y = 0f;
            if (flat.sqrMagnitude < 0.0001f)
                return Quaternion.identity;
            return Quaternion.LookRotation(flat.normalized, Vector3.up);
        }

        private void RefreshScore()
        {
            if (totalLabel != null)
                totalLabel.text = $"TOTAL {Score}";
        }
    }
}
