using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Sandbox.Core
{
    public enum PlayerStance { Standing, Crouching, Proning }

    [DisallowMultipleComponent, DefaultExecutionOrder(-20)]
    [RequireComponent(typeof(CharacterController), typeof(HealthComponent))]
    public sealed class FPSPlayerController : MonoBehaviour
    {
        [SerializeField] private Camera viewCamera;
        [SerializeField] private Transform weaponSocket;
        [SerializeField] private AudioManager audioManager;
        [SerializeField, Min(0f)] private float walkSpeed = 4.4f;
        [SerializeField, Min(0f)] private float sprintSpeed = 7f;
        [SerializeField, Min(0f)] private float crouchSpeed = 2.5f;
        [SerializeField, Min(0f)] private float proneSpeed = 1.25f;
        [SerializeField, Min(0.4f)] private float standHeight = 1.82f;
        [SerializeField, Min(0.4f)] private float crouchHeight = 1.20f;
        [SerializeField, Min(0.35f)] private float proneHeight = 0.62f;
        [SerializeField, Min(0.2f)] private float crouchCameraY = 1.06f;
        [SerializeField, Min(0.2f)] private float proneCameraY = 0.46f;
        [SerializeField, Min(1f)] private float stanceSharpness = 12f;
        [SerializeField, Min(0.1f)] private float acceleration = 24f;
        [SerializeField, Min(0.1f)] private float gravity = 22f;
        [SerializeField, Min(0f)] private float jumpHeight = 0.95f;
        [SerializeField, Min(0f)] private float mouseSensitivity = 1f;
        [SerializeField, Min(0.1f)] private float lookSharpness = 35f;
        [SerializeField, Min(0f)] private float bobHeight = 0.024f;
        [SerializeField, Min(0f)] private float interactionRadius = 1.85f;
        [SerializeField] private LayerMask interactionLayers = ~0;

        private readonly Collider[] hits = new Collider[32];
        private readonly Collider[] ceilingHits = new Collider[16];
        private CharacterController motor;
        private HealthComponent health;
        private Vector3 planarVelocity;
        private Vector3 cameraRest;
        private Vector3 socketRest;
        private Quaternion socketRotation;
        private float targetYaw;
        private float targetPitch;
        private float verticalSpeed;
        private float bobPhase;
        private float bobWeight;
        private float recoil;
        private float currentCameraY;
        private float standingRadius;
        private float standingStepOffset;
        private Vector3 capsuleFoot;
        private bool ignoreLook;
        private FootstepCadence footsteps;
        private bool managedInput;
        private bool acceptsInput = true;

        public Camera ViewCamera => viewCamera;
        public PlayerStance Stance { get; private set; } = PlayerStance.Standing;
        public float HeadingDegrees => Mathf.Repeat(transform.eulerAngles.y, 360f);
        public float StanceSpreadMultiplier => Stance == PlayerStance.Proning ? 0.55f : Stance == PlayerStance.Crouching ? 0.78f : 1f;
        public float StanceRecoilMultiplier => Stance == PlayerStance.Proning ? 0.55f : Stance == PlayerStance.Crouching ? 0.75f : 1f;
        public float LookPitch { get; private set; }
        public bool HasGameplayInput => acceptsInput && Cursor.lockState == CursorLockMode.Locked;
        public string InteractionPrompt { get; private set; }
        public float MovementRatio { get; private set; }
        public float Recoil => recoil;
        public float MouseSensitivity { get => mouseSensitivity; set => mouseSensitivity = Mathf.Clamp(value, 0.1f, 3f); }

        private void Awake()
        {
            motor = GetComponent<CharacterController>();
            health = GetComponent<HealthComponent>();
            targetYaw = transform.eulerAngles.y;
            standHeight = Mathf.Max(standHeight, motor.height);
            standingRadius = motor.radius;
            standingStepOffset = motor.stepOffset;
            capsuleFoot = motor.center - Vector3.up * (motor.height * 0.5f);
            ApplyStance();
            if (viewCamera != null)
            {
                cameraRest = viewCamera.transform.localPosition;
                currentCameraY = cameraRest.y;
                LookPitch = targetPitch = Mathf.DeltaAngle(0f, viewCamera.transform.localEulerAngles.x);
            }
            if (weaponSocket != null)
            {
                socketRest = weaponSocket.localPosition;
                socketRotation = weaponSocket.localRotation;
            }
        }

        private void Start() { if (!managedInput) SetCursor(true); }
        private void OnDisable() => SetCursor(false);

        private void Update()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            bool tab = kb != null && kb.tabKey.wasPressedThisFrame;
            bool jump = kb != null && kb.spaceKey.wasPressedThisFrame;
            bool sprint = kb != null && kb.leftShiftKey.isPressed;
            bool crouchPressed = kb != null && (kb.xKey.wasPressedThisFrame || kb.cKey.wasPressedThisFrame);
            bool pronePressed = kb != null && kb.zKey.wasPressedThisFrame;
            bool adjustStance = kb != null && kb.leftCtrlKey.isPressed;
            bool rise = adjustStance && kb.wKey.wasPressedThisFrame;
            bool lower = adjustStance && kb.sKey.wasPressedThisFrame;
            bool interact = kb != null && kb.eKey.wasPressedThisFrame;
            Vector2 move = kb == null ? Vector2.zero : new Vector2(
                (kb.dKey.isPressed ? 1 : 0) - (kb.aKey.isPressed ? 1 : 0),
                (kb.wKey.isPressed ? 1 : 0) - (kb.sKey.isPressed ? 1 : 0));
            Vector2 look = (Mouse.current?.delta.ReadValue() ?? Vector2.zero) * (0.13f * mouseSensitivity);
#else
            bool tab = Input.GetKeyDown(KeyCode.Tab);
            bool jump = Input.GetKeyDown(KeyCode.Space);
            bool sprint = Input.GetKey(KeyCode.LeftShift);
            bool crouchPressed = Input.GetKeyDown(KeyCode.X) || Input.GetKeyDown(KeyCode.C);
            bool pronePressed = Input.GetKeyDown(KeyCode.Z);
            bool adjustStance = Input.GetKey(KeyCode.LeftControl);
            bool rise = adjustStance && Input.GetKeyDown(KeyCode.W);
            bool lower = adjustStance && Input.GetKeyDown(KeyCode.S);
            bool interact = Input.GetKeyDown(KeyCode.E);
            Vector2 move = new Vector2(
                (Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0),
                (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0));
            Vector2 look = new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * (2.4f * mouseSensitivity);
#endif
            if (!managedInput && tab)
                SetCursor(!HasGameplayInput);

            float dt = Time.deltaTime;
            if (dt <= 0f || !health.IsAlive) return;
            bool canMove = HasGameplayInput && health.IsAlive;
            if (canMove && !ignoreLook)
            {
                targetYaw = Mathf.Repeat(targetYaw + look.x, 360f);
                targetPitch = Mathf.Clamp(targetPitch - look.y, -85f, 85f);
            }
            ignoreLook = false;
            float blend = 1f - Mathf.Exp(-lookSharpness * dt);
            transform.rotation = Quaternion.Euler(0f, Mathf.LerpAngle(transform.eulerAngles.y, targetYaw, blend), 0f);
            LookPitch = Mathf.Lerp(LookPitch, targetPitch, blend);
            if (viewCamera != null)
                viewCamera.transform.localRotation = Quaternion.Euler(LookPitch, 0f, 0f);

            Vector2 input = canMove ? Vector2.ClampMagnitude(move, 1f) : Vector2.zero;
            if (adjustStance) input.y = 0f;
            if (canMove)
            {
                if (rise && Stance != PlayerStance.Standing)
                    SetStance(Stance == PlayerStance.Proning ? PlayerStance.Crouching : PlayerStance.Standing);
                else if (lower && Stance != PlayerStance.Proning)
                    SetStance(Stance == PlayerStance.Standing ? PlayerStance.Crouching : PlayerStance.Proning);
                else if (crouchPressed)
                    SetStance(Stance == PlayerStance.Crouching ? PlayerStance.Standing : PlayerStance.Crouching);
                else if (pronePressed)
                    SetStance(Stance == PlayerStance.Proning ? PlayerStance.Standing : PlayerStance.Proning);
                else if (jump && Stance != PlayerStance.Standing)
                {
                    SetStance(PlayerStance.Standing);
                    jump = false;
                }
            }

            float stanceBlend = 1f - Mathf.Exp(-stanceSharpness * dt);

            Vector3 direction = transform.right * input.x + transform.forward * input.y;
            bool running = sprint && input.y > 0f && Stance == PlayerStance.Standing;
            float moveSpeed = Stance == PlayerStance.Proning ? proneSpeed
                : Stance == PlayerStance.Crouching ? crouchSpeed
                : running ? sprintSpeed : walkSpeed;
            planarVelocity = Vector3.MoveTowards(planarVelocity, direction * moveSpeed, acceleration * dt);
            if (motor.isGrounded && verticalSpeed <= 0f)
                verticalSpeed = canMove && jump && Stance == PlayerStance.Standing ? Mathf.Sqrt(2f * gravity * jumpHeight) : -2f;
            else
                verticalSpeed = Mathf.Max(verticalSpeed - gravity * dt, -32f);

            Vector3 before = transform.position;
            CollisionFlags collision = motor.Move((planarVelocity + Vector3.up * verticalSpeed) * dt);
            if ((collision & CollisionFlags.Above) != 0 && verticalSpeed > 0f)
                verticalSpeed = 0f;

            Vector3 traveled = transform.position - before;
            traveled.y = 0f;
            float stride = traveled.magnitude;
            MovementRatio = Mathf.Clamp01(stride / (dt * Mathf.Max(0.01f, sprintSpeed)));
            float stepStride = Stance == PlayerStance.Proning ? 1.35f : Stance == PlayerStance.Crouching ? 1.6f : running ? 2.15f : 1.85f;
            float stepVolume = Stance == PlayerStance.Proning ? 0.16f : Stance == PlayerStance.Crouching ? 0.26f : running ? 0.64f : 0.46f;
            footsteps.Tick(audioManager, transform.position, canMove && motor.isGrounded && stride > 0.001f ? stride : 0f,
                stepStride, stepVolume);
            bobPhase = Mathf.Repeat(bobPhase + stride * 6f, 4f * Mathf.PI);
            bobWeight = Mathf.MoveTowards(bobWeight, motor.isGrounded && stride > 0.001f ? 1f : 0f, dt * 7f);
            if (viewCamera != null)
            {
                float targetCamY = Stance == PlayerStance.Proning ? proneCameraY
                    : Stance == PlayerStance.Crouching ? crouchCameraY : cameraRest.y;
                currentCameraY = Mathf.Lerp(currentCameraY, targetCamY, stanceBlend);
                float bobScale = Stance == PlayerStance.Proning ? 0.45f : Stance == PlayerStance.Crouching ? 0.7f : 1f;
                viewCamera.transform.localPosition = new Vector3(cameraRest.x, currentCameraY, cameraRest.z) +
                    new Vector3(Mathf.Sin(bobPhase * 0.5f) * 0.45f, Mathf.Cos(bobPhase), 0f) * (bobHeight * bobScale * bobWeight);
            }

            IInteractable nearest = canMove ? PlayerInteraction.FindNearest(gameObject,
                transform.TransformPoint(motor.center), interactionRadius, interactionLayers, hits) : null;
            if (interact) nearest?.Interact(gameObject);
            InteractionPrompt = nearest == null ? null : nearest.InteractionPrompt;
        }

        private void LateUpdate()
        {
            if (weaponSocket == null)
                return;

            weaponSocket.localPosition = socketRest + new Vector3(0f, recoil * 0.04f, -recoil * 0.085f);
            weaponSocket.localRotation = socketRotation * Quaternion.Euler(-recoil * 7f, 0f, 0f);
            recoil = Mathf.MoveTowards(recoil, 0f, Time.deltaTime * 5f);
        }

        public void KickWeapon() => recoil = Mathf.Min(recoil + 0.95f * StanceRecoilMultiplier, 1.35f);

        public void SetStance(PlayerStance target)
        {
            if (target == Stance) return;
            if ((StanceHeight(target) > motor.height || StanceRadius(target) > motor.radius) && !HasHeadroom(target))
            {
                if (target == PlayerStance.Standing && Stance == PlayerStance.Proning && HasHeadroom(PlayerStance.Crouching))
                    target = PlayerStance.Crouching;
                else
                    return;
            }
            Stance = target;
            ApplyStance();
        }

        private float StanceHeight(PlayerStance s) => s == PlayerStance.Proning ? proneHeight
            : s == PlayerStance.Crouching ? crouchHeight : standHeight;

        private float StanceRadius(PlayerStance stance) => Mathf.Min(standingRadius, StanceHeight(stance) * 0.5f);

        private void ApplyStance()
        {
            float height = StanceHeight(Stance);
            float radius = StanceRadius(Stance);
            // Change the shape atomically; only the camera blends between poses.
            if (radius < motor.radius) motor.radius = radius;
            motor.height = height;
            motor.radius = radius;
            motor.center = capsuleFoot + Vector3.up * (height * 0.5f);
            motor.stepOffset = Stance == PlayerStance.Proning ? Mathf.Min(0.10f, standingStepOffset) : standingStepOffset;
        }

        private bool HasHeadroom(PlayerStance target)
        {
            float capsuleRadius = StanceRadius(target);
            float radius = Mathf.Max(0.01f, capsuleRadius - motor.skinWidth - 0.01f);
            Vector3 bottom = transform.TransformPoint(capsuleFoot + Vector3.up * capsuleRadius);
            Vector3 top = transform.TransformPoint(capsuleFoot + Vector3.up * (StanceHeight(target) - capsuleRadius));
            int count = Physics.OverlapCapsuleNonAlloc(bottom, top, radius, ceilingHits, ~0, QueryTriggerInteraction.Ignore);
            if (count == ceilingHits.Length) return false;
            for (int i = 0; i < count; i++)
                if (ceilingHits[i] != null && !ceilingHits[i].transform.IsChildOf(transform) &&
                    !Physics.GetIgnoreLayerCollision(gameObject.layer, ceilingHits[i].gameObject.layer))
                    return false;
            return true;
        }

        public void SetGameplayInput(bool enabled)
        {
            managedInput = true;
            acceptsInput = enabled;
            SetCursor(enabled);
        }

        public void SetWeaponVisible(bool visible)
        {
            if (weaponSocket != null) weaponSocket.gameObject.SetActive(visible);
        }

        public void Teleport(Vector3 position, float yaw, float pitch, PlayerStance stance = PlayerStance.Standing)
        {
            bool wasEnabled = motor.enabled;
            motor.enabled = false;
            targetYaw = Mathf.Repeat(yaw, 360f);
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, targetYaw, 0f));
            LookPitch = targetPitch = Mathf.Clamp(pitch, -85f, 85f);
            if (viewCamera != null)
                viewCamera.transform.localRotation = Quaternion.Euler(LookPitch, 0f, 0f);
            Stance = stance;
            ApplyStance();
            motor.enabled = wasEnabled;
            currentCameraY = stance == PlayerStance.Proning ? proneCameraY : stance == PlayerStance.Crouching ? crouchCameraY : cameraRest.y;
            if (viewCamera != null)
                viewCamera.transform.localPosition = new Vector3(cameraRest.x, currentCameraY, cameraRest.z);
            planarVelocity = Vector3.zero;
            verticalSpeed = 0f;
            bobWeight = 0f;
        }

        public void SetCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
            ignoreLook = true;
        }
    }
}
