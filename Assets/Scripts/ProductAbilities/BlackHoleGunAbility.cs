using UnityEngine;

namespace ShiftGoods
{
    public sealed class BlackHoleGunAbility : ProductAbility
    {
        private const float MuzzleClearance = 0.015f;

        [SerializeField] private BlackHoleShot shotPrefab;
        [SerializeField] private Transform muzzle;
        [SerializeField, Min(0.1f)] private float shotSpeed = 12f;
        [SerializeField, Min(0f)] private float cooldown = 10f;

        private float nextShot;

        public override void Step(Vector3 movement, Ray aim, bool pressed, bool held)
        {
            base.Step(movement, aim, pressed, held);
            if (!pressed || shotPrefab == null || muzzle == null || Time.fixedTime < nextShot)
                return;

            Vector3 origin = FindShotOrigin();
            Vector3 direction = FindAimPoint(aim) - origin;
            direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : muzzle.forward;

            var shot = Instantiate(shotPrefab, origin, Quaternion.LookRotation(direction));
            shot.Launch(Product, direction * shotSpeed);
            nextShot = Time.fixedTime + cooldown;
        }

        private Vector3 FindShotOrigin()
        {
            Vector3 center = Body.worldCenterOfMass;
            Vector3 offset = muzzle.position - center;
            float distance = offset.magnitude;
            if (distance <= MuzzleClearance)
                return muzzle.position;

            // Pull the spawn point back if the barrel reaches into a wall.
            Vector3 direction = offset / distance;
            float radius = shotPrefab.GetComponent<SphereCollider>().radius;
            foreach (RaycastHit hit in Physics.SphereCastAll(center, radius, direction, distance, ~0,
                         QueryTriggerInteraction.Ignore))
            {
                if (hit.rigidbody != Body && hit.distance < distance)
                    distance = Mathf.Max(0f, hit.distance - MuzzleClearance);
            }

            return center + direction * distance;
        }

        private Vector3 FindAimPoint(Ray aim)
        {
            float distance = shotSpeed * BlackHoleShot.FlightSeconds;
            foreach (RaycastHit hit in Physics.RaycastAll(aim, distance, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.rigidbody != Body && hit.distance < distance)
                    distance = hit.distance;
            }

            return aim.GetPoint(distance);
        }
    }
}
