using UnityEngine;

namespace ShiftGoods
{
    public sealed class FanAbility : DirectionalProductAbility
    {
        [SerializeField] private Transform head;
        [SerializeField] private Transform outlet;
        [SerializeField, Min(0f)] private float driveSpeed = 3f;

        private Quaternion restHeadRotation;
        private Vector3 localForward;
        private Vector3 pitchAxis;
        private float outletYaw;

        protected override void Awake()
        {
            base.Awake();
            localForward = outlet != null ? Horizontal(transform.InverseTransformDirection(outlet.forward)).normalized
                : Vector3.forward;
            if (localForward.sqrMagnitude < 0.001f)
                localForward = Vector3.forward;
            outletYaw = Vector3.SignedAngle(Vector3.forward, localForward, Vector3.up);
            pitchAxis = Vector3.Cross(Vector3.up, localForward);
            if (head != null)
                restHeadRotation = head.localRotation;
        }

        private void Start()
        {
            Body.constraints |= RigidbodyConstraints.FreezeRotation;
        }

        public override void Step(Vector3 movement, Ray aim, bool pressed, bool held)
        {
            Quaternion rotation = Body.rotation;
            Vector3 forward = aim.direction.sqrMagnitude > 0.001f ? aim.direction.normalized : rotation * localForward;
            Vector3 planarForward = Horizontal(forward);
            if (planarForward.sqrMagnitude > 0.001f)
            {
                rotation = Quaternion.LookRotation(planarForward, Vector3.up) * Quaternion.Euler(0f, -outletYaw, 0f);
                Body.MoveRotation(rotation);
            }

            if (head != null)
            {
                float pitch = Mathf.Atan2(-forward.y, planarForward.magnitude) * Mathf.Rad2Deg;
                head.localRotation = Quaternion.AngleAxis(pitch, pitchAxis) * restHeadRotation;
            }

            DrivePlanar(movement, driveSpeed);
            Vector3 nozzle = outlet != null
                ? Body.position + rotation * Vector3.Scale(transform.InverseTransformPoint(outlet.position), transform.lossyScale)
                : Body.worldCenterOfMass + rotation * new Vector3(0f, 0.15f, 0.53f);
            UseAirflow(held, nozzle, forward);
            MUSIC.SetFanSound(held);
            if (held)
                MoveObjectsInCone(nozzle, forward, false);
        }

        public override void StopUsing()
        {
            MUSIC.SetFanSound(false);
            base.StopUsing();
        }
    }
}

