using UnityEngine;

namespace KingOrDeath
{
    // Brings a unit's model to life. A rigged model (Animator, see tools/blender_rig.py) plays Idle, Walk (paced by
    // the ground speed), Work (a worker at a tree, deposit or building site, facing it) and Attack (on each blow).
    // Without a rig (wolves, wagons) the "Model" child bobs per stride, leans while moving and lunges on a blow.
    [RequireComponent(typeof(Unit))]
    public class UnitAnimator : MonoBehaviour
    {
        static readonly int Speed = Animator.StringToHash("Speed"),
            Pace = Animator.StringToHash("Pace"),
            WorkFlag = Animator.StringToHash("Work"),
            Strike = Animator.StringToHash("Attack");

        [Tooltip("Ground speed at which the walk clip plays at its own pace, m/s.")]
        public float stride = 4;

        [Tooltip("Procedural bob height per stride, m (unrigged models).")]
        public float bob = .12f;

        Animator animator;
        Transform model;
        WorkerAgent worker;
        Vector3 last,
            restPosition;
        Quaternion restRotation;
        float phase,
            lunge,
            speed;

        void Awake()
        {
            animator = GetComponentInChildren<Animator>();
            model = transform.Find("Model");
            worker = GetComponent<WorkerAgent>();
            if (model)
            {
                restPosition = model.localPosition;
                restRotation = model.localRotation;
            }
            last = transform.position;
        }

        // CombatAgent calls this on every blow or shot.
        public void Attack()
        {
            if (animator)
                animator.SetTrigger(Strike);
            else
                lunge = 1;
        }

        bool Working(out Vector3 at)
        {
            at = default;
            if (!worker)
                return false;
            if (worker.state == "ws.Gathering" && worker.node)
                at = worker.node.transform.position;
            else if (worker.state == "ws.Building" && worker.building)
                at = worker.building.transform.position;
            else
                return false;
            return true;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0)
                return;
            var moved = transform.position - last;
            moved.y = 0;
            last = transform.position;
            // smoothed, so the soft separation nudges do not flicker the walk on and off
            speed = Mathf.Lerp(speed, moved.magnitude / dt, Mathf.Clamp01(dt * 10));
            bool work = Working(out var at);
            if (work)
            {
                var face = at - transform.position;
                face.y = 0;
                if (face.sqrMagnitude > .01f)
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(face), dt * 8);
            }
            if (animator)
            {
                animator.SetFloat(Speed, speed);
                animator.SetFloat(Pace, Mathf.Clamp(speed / stride, .5f, 1.8f));
                animator.SetBool(WorkFlag, work);
                return;
            }
            if (!model)
                return;
            bool walking = speed > .3f;
            phase += speed * dt * 2.2f;
            lunge = Mathf.MoveTowards(lunge, 0, dt * 3.5f);
            float hop = walking ? Mathf.Abs(Mathf.Sin(phase)) * bob : Mathf.Sin(Time.time * 2) * bob * .08f;
            model.localPosition = restPosition + new Vector3(0, hop, Mathf.Sin(lunge * Mathf.PI) * .45f);
            model.localRotation = Quaternion.Euler(walking ? 5 + Mathf.Sin(phase * 2) * 2.5f : 0, 0, walking ? Mathf.Sin(phase) * 3 : 0) * restRotation;
        }
    }
}
