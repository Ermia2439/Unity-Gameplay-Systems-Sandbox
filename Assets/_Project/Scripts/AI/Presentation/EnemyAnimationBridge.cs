using UnityEngine;

namespace Sandbox.AI
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(EnemyAIController))]
    [DefaultExecutionOrder(100)]
    public sealed class EnemyAnimationBridge : MonoBehaviour
    {
        private static readonly int Speed = Animator.StringToHash("Speed");
        private static readonly int IsAttacking = Animator.StringToHash("IsAttacking");
        private static readonly int IsDead = Animator.StringToHash("IsDead");

        [SerializeField] private Animator animator;
        [SerializeField] private Transform unanimatedAttackRoot;

        private EnemyAIController ai;
        private string previousState;
        private Vector3 attackRestPosition;
        private float attackElapsed;

        private void Awake()
        {
            ai = GetComponent<EnemyAIController>();
            if (animator == null)
                animator = GetComponentInChildren<Animator>(true);
            if (unanimatedAttackRoot != null)
                attackRestPosition = unanimatedAttackRoot.localPosition;
        }

        private void Update()
        {
            string state = ai.CurrentStateName;
            bool attacking = state == "Attack" && !ai.IsRecovering;
            if (animator != null && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null)
            {
                animator.SetBool(IsAttacking, attacking);
                animator.SetBool(IsDead, state == "Dead");
                float speed = state is "Patrol" or "Investigate" or "Chase" ? ai.MovementSpeed : 0f;
                if (state == "Patrol" && previousState != state)
                    animator.SetFloat(Speed, speed);
                else
                    animator.SetFloat(Speed, speed, 0.10f, Time.deltaTime);
            }
            previousState = state;

            if (unanimatedAttackRoot != null)
            {
                const float lungeDuration = 0.24f;
                attackElapsed = attacking ? Mathf.Min(attackElapsed + Time.deltaTime, lungeDuration) : 0f;
                float offset = Mathf.Sin(Mathf.PI * attackElapsed / lungeDuration) * 0.12f;
                unanimatedAttackRoot.localPosition = attackRestPosition + Vector3.forward * offset;
            }
        }

        private void OnDisable()
        {
            attackElapsed = 0f;
            if (unanimatedAttackRoot != null)
                unanimatedAttackRoot.localPosition = attackRestPosition;
        }
    }
}
