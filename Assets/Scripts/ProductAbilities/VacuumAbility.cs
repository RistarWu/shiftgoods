using UnityEngine;

namespace ShiftGoods
{
    public sealed class VacuumAbility : DirectionalProductAbility
    {
        [SerializeField, Min(0f)] private float driveSpeed = 4f;
        [SerializeField, Min(0f)] private float nozzleReach = 0.8f;
        [SerializeField] private Transform intake;

        public override void Step(Vector3 movement, Ray aim, bool pressed, bool held)
        {
            Vector3 forward = intake != null ? intake.forward : Body.rotation * Vector3.forward;
            DrivePlanar(movement, driveSpeed);
            TurnChassis(movement, 450f);
            Vector3 nozzle = intake != null ? intake.position : Body.worldCenterOfMass + forward * nozzleReach;
            UseAirflow(held, nozzle + forward * 2.35f, -forward);
            MUSIC.SetVacuumSound(held);

            if (held)
                MoveObjectsInCone(nozzle, forward, true);
        }

        public override void StopUsing()
        {
            base.StopUsing();
            MUSIC.SetVacuumSound(false);
        }
    }
}
