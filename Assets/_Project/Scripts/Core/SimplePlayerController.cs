using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Sandbox.Core
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterController), typeof(HealthComponent))]
    public sealed class SimplePlayerController : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float moveSpeed = 6f;
        [SerializeField, Min(0f)] private float acceleration = 36f;
        [SerializeField, Min(0f)] private float turnSpeed = 900f;
        [SerializeField, Min(0f)] private float interactionRadius = 1.8f;
        [SerializeField] private LayerMask interactionLayers = ~0;

        private readonly Collider[] hits = new Collider[32];
        private CharacterController motor;
        private HealthComponent health;
        private Vector3 velocity;

        private void Awake()
        {
            motor = GetComponent<CharacterController>();
            health = GetComponent<HealthComponent>();
        }

        public void Teleport(Vector3 position, Quaternion rotation)
        {
            CharacterController controller = motor != null ? motor : GetComponent<CharacterController>();
            bool wasEnabled = controller.enabled;
            controller.enabled = false;
            transform.SetPositionAndRotation(position, rotation);
            controller.enabled = wasEnabled;
            velocity = Vector3.zero;
        }

        private void Update()
        {
            if (!health.IsAlive)
            {
                velocity = Vector3.zero;
                return;
            }

            Vector2 input = ReadMovement(out bool interact);
            Vector3 direction = Vector3.ClampMagnitude(new Vector3(input.x, 0f, input.y), 1f);
            float dt = Time.deltaTime;
            velocity = Vector3.MoveTowards(velocity, direction * moveSpeed, acceleration * dt);
            motor.Move((velocity + Vector3.down * 3f) * dt);
            if (direction.sqrMagnitude > 0f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction),
                    turnSpeed * dt);

            if (interact)
                PlayerInteraction.InteractWithNearest(gameObject, transform.TransformPoint(motor.center),
                    interactionRadius, interactionLayers, hits);
        }

        private static Vector2 ReadMovement(out bool interact)
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard keyboard = Keyboard.current;
            interact = keyboard != null && keyboard.eKey.wasPressedThisFrame;
            if (keyboard == null)
                return Vector2.zero;

            bool right = keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed;
            bool left = keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed;
            bool up = keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed;
            bool down = keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed;
#else
            interact = Input.GetKeyDown(KeyCode.E);
            bool right = Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow);
            bool left = Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow);
            bool up = Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow);
            bool down = Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow);
#endif
            return new Vector2((right ? 1 : 0) - (left ? 1 : 0), (up ? 1 : 0) - (down ? 1 : 0));
        }
    }
}
