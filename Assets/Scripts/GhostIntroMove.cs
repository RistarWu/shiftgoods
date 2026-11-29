using UnityEngine;

namespace ShiftGoods
{
    [DisallowMultipleComponent]
    public sealed class GhostIntroMove : MonoBehaviour
    {
        [SerializeField] private Transform position1;
        [SerializeField] private Animator animator;
        [SerializeField] private Camera nextCamera;
        [SerializeField, Min(0f)] private float cameraSwitchDelay = 2f;
        [SerializeField, Min(0f)] private float nextLevelDelay = 4f;

        private static readonly int MoveParameter = Animator.StringToHash("Move");

        private CharacterController controller;
        private PossessionController possession;
        private GhostIntroTarget targetSettings;
        private float wait;
        private float cameraWait;
        private float levelWait;
        private bool moving;
        private bool arrived;
        private bool cameraSwitched;
        private bool levelRequested;
        private bool hasMoveParameter;

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            possession = GetComponent<PossessionController>();

            if (position1 == null)
            {
                GameObject marker = GameObject.Find("position1");
                if (marker != null)
                    position1 = marker.transform;
            }

            if (position1 != null)
                targetSettings = position1.GetComponent<GhostIntroTarget>();

            if (animator == null)
                animator = GetComponentInChildren<Animator>();

            if (nextCamera == null)
            {
                GameObject cameraObject = GameObject.Find("Main Camera (2)");
                if (cameraObject != null)
                    nextCamera = cameraObject.GetComponent<Camera>();
            }

            if (nextCamera != null)
            {
                nextCamera.enabled = false;
                if (nextCamera.TryGetComponent(out AudioListener listener))
                    listener.enabled = false;
            }

            hasMoveParameter = animator != null && HasMoveParameter(animator);
            wait = targetSettings != null ? targetSettings.StartDelay : 2f;
            cameraWait = cameraSwitchDelay;
            levelWait = nextLevelDelay;
            SetMoveAnimation(false);
        }

        private void Update()
        {
            if (position1 == null)
                return;

            if (!arrived)
            {
                UpdateMove();
                return;
            }

            if (!cameraSwitched)
            {
                cameraWait -= Time.deltaTime;
                if (cameraWait > 0f)
                    return;

                SwitchToNextCamera();
                cameraSwitched = true;
                levelWait = nextLevelDelay;
                return;
            }

            if (levelRequested)
                return;

            levelWait -= Time.deltaTime;
            if (levelWait > 0f)
                return;

            levelRequested = true;
            GoToFirstLevel();
        }

        private void UpdateMove()
        {
            if (!moving)
            {
                wait -= Time.deltaTime;
                if (wait > 0f)
                    return;

                moving = true;
                if (possession != null)
                    possession.enabled = false;
                SetMoveAnimation(true);
            }

            float speed = targetSettings != null ? targetSettings.Speed : 2.5f;
            Vector3 target = position1.position;
            Vector3 next = Vector3.MoveTowards(transform.position, target, speed * Time.deltaTime);
            Vector3 delta = next - transform.position;

            Vector3 flat = target - transform.position;
            flat.y = 0f;
            if (flat.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.LookRotation(flat.normalized, Vector3.up);

            if (controller != null && controller.enabled)
                controller.Move(delta);
            else
                transform.position = next;

            if ((transform.position - target).sqrMagnitude <= 0.0004f)
            {
                if (controller != null && controller.enabled)
                {
                    controller.enabled = false;
                    transform.position = target;
                    controller.enabled = true;
                }
                else
                {
                    transform.position = target;
                }

                arrived = true;
                cameraWait = cameraSwitchDelay;
                SetMoveAnimation(false);
            }
        }

        private void SwitchToNextCamera()
        {
            if (nextCamera == null)
                return;

            Camera current = Camera.main;
            if (current != null && current != nextCamera)
            {
                if (current.TryGetComponent(out CameraIntroMove introMove))
                    introMove.enabled = false;
                if (current.TryGetComponent(out AudioListener currentListener))
                    currentListener.enabled = false;
                current.enabled = false;
                current.tag = "Untagged";
            }

            nextCamera.tag = "MainCamera";
            nextCamera.enabled = true;
            if (nextCamera.TryGetComponent(out AudioListener nextListener))
                nextListener.enabled = true;
        }

        private void GoToFirstLevel()
        {
            GameFlow flow = FindFirstObjectByType<GameFlow>();
            if (flow != null)
            {
                flow.FinishIntro();
                return;
            }

            if (Application.CanStreamedLevelBeLoaded(GameFlow.FirstLevel))
                UnityEngine.SceneManagement.SceneManager.LoadScene(GameFlow.FirstLevel);
        }

        private void SetMoveAnimation(bool walking)
        {
            if (!hasMoveParameter || animator == null)
                return;
            animator.SetInteger(MoveParameter, walking ? 1 : 0);
        }

        private static bool HasMoveParameter(Animator anim)
        {
            foreach (AnimatorControllerParameter parameter in anim.parameters)
            {
                if (parameter.nameHash == MoveParameter
                    && parameter.type == AnimatorControllerParameterType.Int)
                    return true;
            }
            return false;
        }
    }
}
