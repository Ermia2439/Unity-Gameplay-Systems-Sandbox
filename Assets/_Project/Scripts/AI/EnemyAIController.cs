using System.Collections.Generic;
using Sandbox.Core;
using UnityEngine;
using UnityEngine.AI;

namespace Sandbox.AI
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(AIPerception), typeof(HealthComponent), typeof(CharacterController))]
    public sealed class EnemyAIController : MonoBehaviour
    {
        private const float GroundedGetUpDelay = 1f;

        [SerializeField] private Transform[] waypoints = new Transform[0];
        [SerializeField, Min(0f)] private float patrolSpeed = 2f;
        [SerializeField, Min(0f)] private float chaseSpeed = 4f;
        [SerializeField, Min(0f)] private float turnSpeed = 540f;
        [SerializeField, Min(0.1f)] private float attackRange = 1.5f;
        [SerializeField, Min(1f)] private float pistolRange = 9f;
        [SerializeField, Min(0.1f)] private float attackInterval = 0.85f;
        [SerializeField, Min(0f)] private float attackDamage = 12f;
        [SerializeField] private GameObject livingVisual;
        [SerializeField] private NoiseEvent noise;
        [SerializeField] private AudioManager audioManager;
        [SerializeField, Min(0f)] private float hearingRadius = 17f;
        [SerializeField, Min(0.1f)] private float searchDuration = 6.5f;
        [SerializeField, Min(0f)] private float contactMemory = 1.25f;

        private readonly RaycastHit[] hearingHits = new RaycastHit[16];
        private readonly Collider[] hearingOverlaps = new Collider[16];
        private readonly StateMachine machine = new StateMachine();
        private NavMeshPath investigationPath;
        private EnemyPatrolState patrol;
        private EnemyInvestigateState investigate;
        private EnemyChaseState chase;
        private EnemyAttackState attack;
        private EnemyDeadState dead;
        private AIPerception perception;
        private HealthComponent health;
        private CharacterController motor;
        private NavMeshAgent agent;
        private EnemyRagdollController ragdoll;
        private EnemyPistol pistol;
        private Pose spawn;
        private int waypointIndex;
        private float nextAttack;
        private float nextPath;
        private Vector3 investigationDestination;
        private Quaternion searchHeading;
        private float searchStartedAt = -1f;
        private int lastMoveFrame = -2;
        private Vector3 deathVelocity;
        private FootstepCadence footsteps;
        private float groundSince = -1f;
        private bool ragdolled;
        private bool gettingUp;
        private float lastSeenAt = float.NegativeInfinity;
        private float verticalSpeed;
        private bool falling;
        private bool hasGunshotTarget;
        private Vector3? recoveryThreat;

        private bool OnNavMesh => agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh;
        private float AttackRange => pistol != null ? pistolRange : attackRange;
        private bool HasRecentContact => Time.time - lastSeenAt <= contactMemory;

        public string CurrentStateName => (machine.CurrentState as EnemyState)?.Name ?? "Idle";
        public Vector3 LastKnownTargetPosition { get; private set; }
        internal float MovementSpeed => motor.enabled && lastMoveFrame == Time.frameCount
            ? new Vector2(motor.velocity.x, motor.velocity.z).magnitude : 0f;
        public bool HasHitZones => ragdoll != null && ragdoll.HasHitZones;
        public bool IsTripped => ragdolled;
        internal bool IsRecovering => ragdolled || gettingUp;

        private void Awake()
        {
            perception = GetComponent<AIPerception>();
            health = GetComponent<HealthComponent>();
            motor = GetComponent<CharacterController>();
            agent = GetComponent<NavMeshAgent>();
            ragdoll = GetComponent<EnemyRagdollController>();
            pistol = GetComponent<EnemyPistol>();
            if (agent != null)
            {
                investigationPath = new NavMeshPath();
                agent.updatePosition = false;
                agent.updateRotation = false;
            }
            spawn = new Pose(transform.position, transform.rotation);
            patrol = new EnemyPatrolState(this);
            investigate = new EnemyInvestigateState(this);
            chase = new EnemyChaseState(this);
            attack = new EnemyAttackState(this);
            dead = new EnemyDeadState(this);
        }

        private void OnEnable()
        {
            health.OnDied += HandleDeath;
            if (noise != null)
            {
                noise.Raised += Hear;
                noise.GunshotRaised += HearGunshot;
                noise.ImpactRaised += HearImpact;
                noise.NearMissRaised += HearNearMiss;
            }
            if (machine.CurrentState == null)
                machine.ChangeState(patrol);
            else if (machine.CurrentState == dead)
                Respawn();
        }

        private void Start()
        {
            EnableNavigation();
            if (machine.CurrentState == patrol)
                patrol.Enter();
        }

        private void OnDisable()
        {
            health.OnDied -= HandleDeath;
            if (noise != null)
            {
                noise.Raised -= Hear;
                noise.GunshotRaised -= HearGunshot;
                noise.ImpactRaised -= HearImpact;
                noise.NearMissRaised -= HearNearMiss;
            }
            StopNavigation();
        }

        private void Hear(Vector3 position, float radius)
        {
            if (CanInvestigateSound && !hasGunshotTarget && WithinHearingRange(position, Mathf.Min(hearingRadius, radius)))
                InvestigateAt(position);
        }

        private void HearGunshot(Vector3 origin, float radius, Transform owner)
        {
            if (!CanInvestigateSound || !WithinHearingRange(origin, radius) || !IsHostileShooter(owner)) return;
            hasGunshotTarget = true;
            InvestigateAt(origin);
        }

        private bool CanInvestigateSound => health.IsAlive && !IsRecovering && !perception.HasTarget && !HasRecentContact;

        private bool WithinHearingRange(Vector3 position, float radius) =>
            radius > 0f && (position - transform.position).sqrMagnitude <= radius * radius;

        private bool IsHostileShooter(Transform owner) =>
            owner != null && !IsRelated(owner) && !owner.TryGetComponent<EnemyAIController>(out _);

        private void InvestigateAt(Vector3 position)
        {
            LastKnownTargetPosition = position;
            ResetSearch();
            machine.ChangeState(investigate);
        }

        internal void ReactToProjectileHit(Transform owner)
        {
            if (!isActiveAndEnabled || !health.IsAlive || !IsHostileShooter(owner)) return;
            Vector3 position = owner.position;
            if (IsRecovering)
            {
                recoveryThreat = position;
                return;
            }

            hasGunshotTarget = true;
            Vector3 facing = PlanarOffset(position);
            if (facing.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.LookRotation(facing);
            if (!perception.HasTarget)
                InvestigateAt(position);
            else
                LastKnownTargetPosition = position;
        }

        private void ResetSearch()
        {
            searchStartedAt = -1f;
            nextPath = 0f;
        }

        private void HearImpact(Vector3 position, float radius, Transform owner, HashSet<Transform> heard)
        {
            if (hasGunshotTarget || !CanInvestigateSound ||
                !WithinHearingRange(position, Mathf.Min(hearingRadius, radius)) || !IsHostileShooter(owner) || !heard.Add(transform))
                return;

            InvestigateAt(owner.position);
        }

        private void HearNearMiss(Vector3 start, Vector3 end, float radius, Transform owner, Transform hit,
            LayerMask obstructionLayers, HashSet<Transform> heard)
        {
            Transform listener = transform;
            if (hasGunshotTarget || !CanInvestigateSound || heard.Contains(listener) || !IsHostileShooter(owner) || IsRelated(hit) ||
                (machine.CurrentState != patrol && machine.CurrentState != investigate))
                return;

            Vector3 segment = end - start;
            float lengthSquared = segment.sqrMagnitude;
            if (lengthSquared <= 0.000001f)
                return;

            Vector3 listenerPosition = motor.bounds.center;
            Vector3 closest = start + segment * Mathf.Clamp01(Vector3.Dot(listenerPosition - start, segment) / lengthSquared);
            float reach = Mathf.Min(hearingRadius, radius);
            Vector3 offset = closest - listenerPosition;
            if (reach <= 0f || offset.sqrMagnitude > reach * reach ||
                HearingObstructed(listenerPosition, closest, owner, obstructionLayers))
                return;

            heard.Add(listener);
            InvestigateAt(owner.position);
        }

        private bool HearingObstructed(Vector3 origin, Vector3 destination, Transform owner, LayerMask layers)
        {
            int overlapCount = Physics.OverlapSphereNonAlloc(origin, 0.01f, hearingOverlaps, layers,
                QueryTriggerInteraction.Ignore);
            if (overlapCount == hearingOverlaps.Length)
                return true;
            for (int i = 0; i < overlapCount; i++)
            {
                Collider obstacle = hearingOverlaps[i];
                hearingOverlaps[i] = null;
                if (!IsRelated(obstacle.transform) && (owner == null || !obstacle.transform.IsChildOf(owner)))
                    return true;
            }

            Vector3 offset = destination - origin;
            float distance = offset.magnitude;
            if (distance <= 0.0001f)
                return false;

            int count = Physics.RaycastNonAlloc(origin, offset / distance, hearingHits, distance, layers,
                QueryTriggerInteraction.Ignore);
            if (count == hearingHits.Length)
                return true;
            for (int i = 0; i < count; i++)
            {
                Transform obstacle = hearingHits[i].transform;
                if (obstacle != null && !IsRelated(obstacle) && (owner == null || !obstacle.IsChildOf(owner)))
                    return true;
            }
            return false;
        }

        private bool IsRelated(Transform other) => other != null &&
            (other == transform || other.IsChildOf(transform) || transform.IsChildOf(other));

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            if (!health.IsAlive)
            {
                HandleDeath();
                return;
            }
            else if (IsTripped)
            {
                if (!ragdoll.TryGetGround(out Vector3 floor)) groundSince = -1f;
                else if (groundSince < 0f) groundSince = Time.time;
                else if (Time.time >= groundSince + GroundedGetUpDelay) RecoverFromTrip(floor);
                return;
            }
            if (gettingUp)
            {
                if (!ragdoll.GetUpPlaying) FinishRecovery();
                return;
            }
            if (!motor.isGrounded)
            {
                if (!falling)
                {
                    Vector3 foot = transform.TransformPoint(motor.center - Vector3.up * (motor.height * 0.5f));
                    if (ragdoll != null && !ragdoll.TryFindGround(foot + Vector3.up * 0.12f, 0.95f, out _) &&
                        BeginRagdoll(foot, Vector3.zero)) return;
                    falling = true;
                    StopNavigation();
                    if (agent != null) agent.enabled = false;
                    pistol?.SetAim(null);
                }
                MoveMotor(Vector3.zero, dt);
                if (!motor.isGrounded) return;
                falling = false;
                EnableNavigation();
                if (machine.CurrentState == patrol) patrol.Enter();
                return;
            }
            if (perception.isActiveAndEnabled && perception.Scan(Time.time))
            {
                LastKnownTargetPosition = perception.VisibleTarget.position;
                lastSeenAt = Time.time;
            }

            machine.Tick(dt);
            Vector3 target = default;
            bool aiming = (machine.CurrentState == attack || machine.CurrentState == chase) &&
                (perception.TryGetAimPoint(out target, pistol) || perception.TryGetAimPoint(out target));
            pistol?.SetAim(aiming ? target : null);
            if (lastMoveFrame != Time.frameCount)
            {
                MoveMotor(Vector3.zero, dt);
                footsteps.Tick(audioManager, transform.position, 0f, 1f, 0f);
            }
        }

        public void Trip(Vector3 point, Vector3 impulse)
        {
            if (IsTripped || !health.IsAlive || ragdoll == null) return;
            BeginRagdoll(point, impulse);
        }

        private bool BeginRagdoll(Vector3 point, Vector3 impulse)
        {
            Vector3 velocity = motor.enabled ? motor.velocity : Vector3.zero;
            StopNavigation();
            motor.enabled = false;
            if (agent != null) agent.enabled = false;
            if (!ragdoll.Activate(point, impulse, velocity))
            {
                if (!gettingUp)
                {
                    motor.enabled = true;
                    EnableNavigation();
                }
                return false;
            }
            pistol?.SetAim(null);
            groundSince = -1f;
            gettingUp = false;
            ragdolled = true;
            return true;
        }

        private void RecoverFromTrip(Vector3 landing)
        {
            ragdolled = false;
            Vector3 foot = motor.center - Vector3.up * (motor.height * 0.5f);
            gettingUp = ragdoll.PlayGetUp(landing, foot);
            if (!gettingUp) FinishRecovery();
        }

        private void FinishRecovery()
        {
            gettingUp = false;
            ragdoll.FinishGetUp();
            motor.enabled = true;
            EnableNavigation();
            verticalSpeed = 0f;
            falling = false;
            perception.ClearTarget();
            lastSeenAt = float.NegativeInfinity;
            hasGunshotTarget = recoveryThreat.HasValue;
            InvestigateAt(recoveryThreat ?? transform.position);
            recoveryThreat = null;
        }

        public void Respawn()
        {
            motor.enabled = false;
            if (agent != null)
                agent.enabled = false;
            if (ragdoll != null)
                ragdoll.ResetRagdoll();
            pistol?.Reattach();
            ragdolled = gettingUp = false;
            recoveryThreat = null;
            groundSince = -1f;
            verticalSpeed = 0f;
            falling = false;
            transform.SetPositionAndRotation(spawn.position, spawn.rotation);
            motor.enabled = true;
            EnableNavigation();
            if (livingVisual != null)
                livingVisual.SetActive(true);

            health.ResetHealth();
            perception.ClearTarget();
            lastSeenAt = float.NegativeInfinity;
            waypointIndex = 0;
            nextAttack = 0f;
            LastKnownTargetPosition = default;
            lastMoveFrame = -2;
            ResetSearch();
            if (machine.CurrentState == patrol) patrol.Enter();
            else machine.ChangeState(patrol);
        }

        private void HandleDeath()
        {
            if (machine.CurrentState == dead)
                return;

            // The controller drives actual world movement; the agent only steers it.
            deathVelocity = motor.enabled && lastMoveFrame >= Time.frameCount - 1 ? motor.velocity : Vector3.zero;
            machine.ChangeState(dead);
            ragdolled = gettingUp = false;
        }

        private Vector3 PlanarOffset(Vector3 point)
        {
            Vector3 offset = point - transform.position;
            offset.y = 0f;
            return offset;
        }

        private void Face(Vector3 offset, float dt)
        {
            if (offset.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(offset),
                    turnSpeed * dt);
        }

        private void EnableNavigation()
        {
            if (agent == null || OnNavMesh)
                return;

            agent.enabled = false;
            var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
            if (NavMesh.SamplePosition(transform.position, out _, 0.7f, filter))
                agent.enabled = true;
        }

        private void StopNavigation()
        {
            if (OnNavMesh)
                agent.ResetPath();
            nextPath = 0f;
        }

        private void MoveTo(Vector3 point, float speed, float dt, bool faceTarget = false)
        {
            Vector3 step = Vector3.ClampMagnitude(PlanarOffset(point), speed * dt);
            if (OnNavMesh)
            {
                agent.isStopped = false;
                agent.speed = speed;
                agent.nextPosition = transform.position;
                if (Time.time >= nextPath)
                {
                    nextPath = Time.time + 0.2f;
                    var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
                    if (NavMesh.SamplePosition(point, out NavMeshHit target, 2f, filter))
                        agent.SetDestination(target.position);
                    else
                        agent.ResetPath();
                }
                step = agent.desiredVelocity * dt;
                step.y = 0f;
            }

            Move(step, point, dt, faceTarget);
        }

        private void Move(Vector3 step, Vector3 point, float dt, bool faceTarget = false)
        {
            Face(!faceTarget && step.sqrMagnitude > 0.0001f ? step.normalized : PlanarOffset(point), dt);
            MoveMotor(step, dt);
            lastMoveFrame = Time.frameCount;
            float speed = MovementSpeed;
            if (OnNavMesh) speed = Mathf.Min(speed, agent.desiredVelocity.magnitude);
            footsteps.Tick(audioManager, transform.position, motor.isGrounded && speed > 0.15f ? speed * dt : 0f,
                Mathf.Lerp(1.15f, 1.75f, Mathf.InverseLerp(patrolSpeed, chaseSpeed, speed)), 0.29f);
        }

        private void MoveMotor(Vector3 step, float dt)
        {
            verticalSpeed = motor.isGrounded ? -2f : Mathf.Max(-45f, verticalSpeed + Physics.gravity.y * dt);
            if ((motor.Move(step + Vector3.up * (verticalSpeed * dt)) & CollisionFlags.Below) != 0)
                verticalSpeed = -2f;
        }

        private bool ReachLastKnownPosition(float dt)
        {
            Vector3 point = LastKnownTargetPosition;
            if (!OnNavMesh)
            {
                if (PlanarOffset(point).sqrMagnitude <= 0.04f)
                    return true;
                MoveTo(point, chaseSpeed, dt);
                return false;
            }

            agent.speed = chaseSpeed;
            agent.isStopped = false;
            agent.nextPosition = transform.position;
            if (Time.time >= nextPath)
            {
                nextPath = Time.time + 0.5f;
                var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
                if (NavMesh.SamplePosition(point, out NavMeshHit hit, 2f, filter) &&
                    agent.CalculatePath(hit.position, investigationPath))
                {
                    // Approach the closest reachable point if the target is behind cover.
                    Vector3[] corners = investigationPath.corners;
                    if (corners.Length > 0)
                    {
                        investigationDestination = corners[corners.Length - 1];
                        if (agent.SetPath(investigationPath))
                            return PlanarOffset(investigationDestination).sqrMagnitude <= 0.04f;
                    }
                }
                return true;
            }

            if (PlanarOffset(investigationDestination).sqrMagnitude <= 0.04f ||
                !agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.05f)
                return true;

            Vector3 step = agent.desiredVelocity * dt;
            step.y = 0f;
            Move(step, investigationDestination, dt);
            return false;
        }

        private abstract class EnemyState : IState
        {
            protected readonly EnemyAIController Enemy;
            public abstract string Name { get; }

            protected EnemyState(EnemyAIController enemy) => Enemy = enemy;

            public virtual void Enter() { }
            public abstract void Tick(float dt);
            public void Exit() => Enemy.StopNavigation();
        }

        private sealed class EnemyPatrolState : EnemyState
        {
            private Vector3 destination;
            private bool hasDestination;
            private float checkProgressAt;
            private Vector3 lastProgressPosition;

            public EnemyPatrolState(EnemyAIController enemy) : base(enemy) { }
            public override string Name => "Patrol";

            public override void Enter()
            {
                Enemy.hasGunshotTarget = false;
                Enemy.nextAttack = 0f;
                Enemy.ResetSearch();
                Enemy.StopNavigation();
                if (Enemy.OnNavMesh)
                {
                    Enemy.agent.isStopped = false;
                    Enemy.agent.speed = Enemy.patrolSpeed;
                }
                SelectWaypoint();
            }

            private void SelectWaypoint()
            {
                hasDestination = false;
                lastProgressPosition = Enemy.transform.position;
                checkProgressAt = Time.time + 1f;
                int count = Enemy.waypoints.Length;
                for (int i = 0; i < count; i++)
                {
                    Transform waypoint = Enemy.waypoints[Enemy.waypointIndex];
                    Enemy.waypointIndex = (Enemy.waypointIndex + 1) % count;
                    if (waypoint == null)
                        continue;

                    Vector3 point = waypoint.position;
                    if (Enemy.OnNavMesh)
                    {
                        NavMeshAgent agent = Enemy.agent;
                        var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
                        if (!NavMesh.SamplePosition(point, out NavMeshHit hit, 2f, filter))
                            continue;
                        point = hit.position;
                    }
                    if (Enemy.PlanarOffset(point).sqrMagnitude <= 0.04f ||
                        Enemy.OnNavMesh && !Enemy.agent.SetDestination(point))
                        continue;
                    destination = point;
                    hasDestination = true;
                    break;
                }
                if (!hasDestination && Enemy.OnNavMesh)
                    Enemy.agent.ResetPath();
            }

            public override void Tick(float dt)
            {
                if (Enemy.perception.HasTarget)
                {
                    Enemy.machine.ChangeState(Enemy.chase);
                    return;
                }

                if (Enemy.waypoints.Length == 0)
                    return;

                bool navigating = Enemy.OnNavMesh;
                NavMeshAgent agent = Enemy.agent;
                if (!hasDestination)
                {
                    if (Time.time >= checkProgressAt)
                        SelectWaypoint();
                    return;
                }
                if (Enemy.PlanarOffset(destination).sqrMagnitude <= 0.04f || navigating && !agent.pathPending &&
                    (!agent.hasPath || agent.pathStatus != NavMeshPathStatus.PathComplete ||
                     agent.remainingDistance <= agent.stoppingDistance + 0.05f))
                {
                    SelectWaypoint();
                    return;
                }
                if (Time.time >= checkProgressAt)
                {
                    if (Enemy.PlanarOffset(lastProgressPosition).sqrMagnitude < 0.01f)
                    {
                        SelectWaypoint();
                        return;
                    }
                    lastProgressPosition = Enemy.transform.position;
                    checkProgressAt = Time.time + 1f;
                }

                Vector3 step = Vector3.ClampMagnitude(Enemy.PlanarOffset(destination), Enemy.patrolSpeed * dt);
                if (navigating)
                {
                    agent.nextPosition = Enemy.transform.position;
                    step = agent.desiredVelocity * dt;
                    step.y = 0f;
                }
                Enemy.Move(step, destination, dt);
            }
        }

        private sealed class EnemyInvestigateState : EnemyState
        {
            public EnemyInvestigateState(EnemyAIController enemy) : base(enemy) { }
            public override string Name => "Investigate";

            public override void Enter() => Enemy.ResetSearch();

            public override void Tick(float dt)
            {
                if (Enemy.perception.HasTarget)
                {
                    Enemy.machine.ChangeState(Enemy.chase);
                    return;
                }

                if (Enemy.searchStartedAt < 0f)
                {
                    if (!Enemy.ReachLastKnownPosition(dt))
                        return;

                    Enemy.StopNavigation();
                    Enemy.searchHeading = Enemy.transform.rotation;
                    Enemy.searchStartedAt = Time.time;
                }

                float progress = (Time.time - Enemy.searchStartedAt) / Enemy.searchDuration;
                if (progress >= 1f)
                {
                    Enemy.machine.ChangeState(Enemy.patrol);
                    return;
                }

                float yaw = 65f * Mathf.Sin(progress * 2f * Mathf.PI);
                Quaternion facing = Enemy.searchHeading * Quaternion.Euler(0f, yaw, 0f);
                Enemy.Face(facing * Vector3.forward, dt);
            }
        }

        private sealed class EnemyChaseState : EnemyState
        {
            private float recheckAttackAt;
            public EnemyChaseState(EnemyAIController enemy) : base(enemy) { }
            public override string Name => "Chase";

            public void Reposition() => recheckAttackAt = Time.time + 0.45f;

            public override void Tick(float dt)
            {
                if (!Enemy.perception.HasTarget)
                {
                    if (!Enemy.HasRecentContact)
                        Enemy.machine.ChangeState(Enemy.investigate);
                    else if (!Enemy.ReachLastKnownPosition(dt))
                        return;
                    else
                    {
                        Enemy.StopNavigation();
                        Enemy.Face(Enemy.PlanarOffset(Enemy.LastKnownTargetPosition), dt);
                    }
                    return;
                }

                Vector3 target = Enemy.perception.VisibleTarget.position;
                float range = Enemy.AttackRange;
                if (Time.time >= recheckAttackAt && (target - Enemy.transform.position).sqrMagnitude <= range * range)
                    Enemy.machine.ChangeState(Enemy.attack);
                else
                    Enemy.MoveTo(target, Enemy.chaseSpeed, dt, true);
            }
        }

        private sealed class EnemyAttackState : EnemyState
        {
            private float blockedSince;
            public EnemyAttackState(EnemyAIController enemy) : base(enemy) { }
            public override string Name => "Attack";

            public override void Enter()
            {
                blockedSince = -1f;
                if (Enemy.OnNavMesh)
                    Enemy.agent.isStopped = true;
                if (Enemy.pistol != null)
                    Enemy.nextAttack = Mathf.Max(Enemy.nextAttack, Time.time + 0.2f);
            }

            public override void Tick(float dt)
            {
                if (!Enemy.perception.HasTarget)
                {
                    Enemy.machine.ChangeState(Enemy.HasRecentContact ? Enemy.chase : Enemy.investigate);
                    return;
                }

                Vector3 target = Enemy.perception.VisibleTarget.position;
                float disengageRange = Enemy.AttackRange + 0.5f;
                if ((target - Enemy.transform.position).sqrMagnitude > disengageRange * disengageRange)
                {
                    Enemy.machine.ChangeState(Enemy.chase);
                    return;
                }

                Vector3 facing = Enemy.PlanarOffset(target);
                Enemy.Face(facing, dt);
                if (Enemy.pistol != null)
                {
                    if (!Enemy.perception.TryGetAimPoint(out Vector3 aimPoint, Enemy.pistol))
                    {
                        if (blockedSince < 0f) blockedSince = Time.time;
                        if (Time.time - blockedSince >= 0.35f)
                        {
                            Enemy.chase.Reposition();
                            Enemy.machine.ChangeState(Enemy.chase);
                        }
                        return;
                    }
                    blockedSince = -1f;
                    if (Time.time >= Enemy.nextAttack && Vector3.Angle(Enemy.transform.forward, facing) <= 8f &&
                        Enemy.pistol.TryFire(aimPoint, Enemy.attackDamage))
                        Enemy.nextAttack = Time.time + Enemy.attackInterval;
                    return;
                }
                if (Time.time >= Enemy.nextAttack && Enemy.perception.TryGetAttackTarget(out IDamageable damageable))
                {
                    Enemy.nextAttack = Time.time + Enemy.attackInterval;
                    damageable.TakeDamage(Enemy.attackDamage);
                }
            }
        }

        private sealed class EnemyDeadState : EnemyState
        {
            public EnemyDeadState(EnemyAIController enemy) : base(enemy) { }
            public override string Name => "Dead";

            public override void Enter()
            {
                Enemy.perception.ClearTarget();
                Enemy.motor.enabled = false;
                if (Enemy.agent != null)
                    Enemy.agent.enabled = false;
                Enemy.pistol?.Drop(Enemy.deathVelocity);
                bool ragdolled = Enemy.IsTripped || Enemy.ragdoll != null &&
                    Enemy.ragdoll.Activate(Enemy.health.LastHitPoint, Enemy.health.LastHitImpulse, Enemy.deathVelocity);
                if (!ragdolled && Enemy.livingVisual != null)
                    Enemy.livingVisual.SetActive(false);
            }

            public override void Tick(float dt) { }
        }
    }
}
