using UnityEngine;

namespace KingOrDeath
{
    public enum RemainsState
    {
        Exposed,
        Carried,
        Hidden,
        Buried,
        Burned,
        Decayed,
    }

    public enum CorpseAction
    {
        Bury,
        Burn,
        Hide,
        Carry,
        Leave,
    }

    public class Corpse : MonoBehaviour
    {
        static int nextId = 1;

        // Stable across save/load, like Unit.id, so a cleanup job keeps its body.
        [System.NonSerialized]
        public int id;
        public UnitKind kind;
        public Faction faction;
        public float diedAt;
        public RemainsState state;
        public bool claimed;
        public float Influence =>
            state == RemainsState.Exposed ? 1
            : state == RemainsState.Hidden ? .25f
            : 0;

        // Centre of the lying body on the ground, in this object's frame: where a bearer holds it and a grave goes.
        public Vector3 middle;

        static readonly int Death = Animator.StringToHash("Death");
        const float TipSeconds = .6f;

        Transform model;
        Animator animator;
        Vector3 pivot,
            restPosition;
        Quaternion restRotation;
        float tip = 1;
        bool settled;
        readonly System.Collections.Generic.List<Mesh> baked = new System.Collections.Generic.List<Mesh>();

        void Awake() => id = nextId++;

        // Lays the dead unit's model down: a rigged one plays its Death clip (tools/blender_rig.py), anything else
        // tips onto its side about its left edge. instant: a loaded body, already lying still.
        public void Fall(Transform body, bool instant)
        {
            model = body;
            animator = body.GetComponentInChildren<Animator>();
            var standing = LocalBounds();
            Fit(standing);
            if (animator && animator.runtimeAnimatorController && animator.HasState(0, Death))
            {
                // off screen a culled animator would never reach the last pose
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                if (instant)
                    animator.Play(Death, 0, 1);
                else
                    animator.CrossFadeInFixedTime(Death, .1f);
                middle = new Vector3(0, 0, -standing.size.y / 2); // falls backward about the feet
                return;
            }
            animator = null;
            restPosition = model.localPosition;
            restRotation = model.localRotation;
            pivot = new Vector3(standing.min.x, 0, standing.center.z);
            middle = new Vector3(standing.min.x - standing.size.y / 2, 0, standing.center.z);
            tip = instant ? 1 : 0;
            Tip();
            if (instant)
                Settle();
        }

        void Tip()
        {
            var turn = Quaternion.AngleAxis(90 * tip * tip, Vector3.forward); // gathers speed like a real fall
            model.localRotation = turn * restRotation;
            model.localPosition = pivot + turn * (restPosition - pivot);
        }

        void Update()
        {
            if (settled || !model)
                return;
            if (animator)
            {
                var st = animator.GetCurrentAnimatorStateInfo(0);
                if (st.shortNameHash == Death && st.normalizedTime >= 1 && !animator.IsInTransition(0))
                    Settle();
                return;
            }
            tip = Mathf.MoveTowards(tip, 1, Time.deltaTime / TipSeconds);
            Tip();
            if (tip >= 1)
                Settle();
        }

        // Still at last: a skinned body becomes a plain mesh (no skinning or animation every frame), the hit box fits it.
        void Settle()
        {
            settled = true;
            foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = new Mesh { name = "Remains" };
                skin.BakeMesh(mesh, true);
                baked.Add(mesh);
                var go = skin.gameObject;
                var materials = skin.sharedMaterials;
                var shadows = skin.shadowCastingMode;
                bool shown = skin.enabled;
                DestroyImmediate(skin);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterials = materials;
                r.shadowCastingMode = shadows;
                r.enabled = shown;
            }
            if (animator)
                Destroy(animator);
            var b = LocalBounds();
            Fit(b);
            middle = new Vector3(b.center.x, 0, b.center.z);
        }

        // The model's bounds in this object's frame (its yaw undone), relative to its position.
        Bounds LocalBounds()
        {
            var turn = transform.rotation;
            transform.rotation = Quaternion.identity;
            var rs = model.GetComponentsInChildren<Renderer>(true);
            var b = rs.Length > 0 ? rs[0].bounds : new Bounds(transform.position, Vector3.one);
            foreach (var r in rs)
                b.Encapsulate(r.bounds);
            transform.rotation = turn;
            b.center -= transform.position;
            return b;
        }

        void Fit(Bounds b)
        {
            var box = GetComponent<BoxCollider>();
            box.center = b.center;
            box.size = Vector3.Max(b.size, new Vector3(.8f, .5f, .8f));
        }

        // Across the bearer's shoulders while carried.
        public void Hold(Transform bearer)
        {
            var hit = bearer.GetComponent<Collider>();
            float height = hit ? hit.bounds.max.y - bearer.position.y : 1.8f;
            transform.rotation = bearer.rotation * Quaternion.Euler(0, 90, 0);
            transform.position = bearer.position + Vector3.up * height * .7f - transform.rotation * middle;
        }

        void OnDestroy()
        {
            foreach (var m in baked)
                Destroy(m);
        }

        public void Restore(int saved)
        {
            if (saved <= 0)
                return;
            id = saved;
            nextId = Mathf.Max(nextId, saved + 1);
        }

        public void Apply(CorpseAction action, bool notify = true)
        {
            claimed = false;
            if (action == CorpseAction.Carry)
            {
                state = RemainsState.Carried;
                claimed = true;
                return;
            }
            state =
                action == CorpseAction.Bury ? RemainsState.Buried
                : action == CorpseAction.Burn ? RemainsState.Burned
                : action == CorpseAction.Hide ? RemainsState.Hidden
                : RemainsState.Exposed;
            if (state == RemainsState.Buried || state == RemainsState.Burned)
            {
                foreach (var r in GetComponentsInChildren<Renderer>())
                    r.enabled = false;
                var marker = ModelFactory.Part(
                    state == RemainsState.Buried ? "Grave marker" : "Ashes",
                    PrimitiveType.Cube,
                    transform,
                    Vector3.zero,
                    state == RemainsState.Buried
                        ? new Vector3(.2f, .8f, .15f)
                        : new Vector3(1.4f, .06f, .6f),
                    ModelFactory.Material(
                        state == RemainsState.Buried
                            ? ModelFactory.Wood
                            : new Color(.12f, .12f, .12f)
                    )
                );
                marker.transform.SetPositionAndRotation(transform.TransformPoint(middle) + Vector3.up * .2f, transform.rotation);
            }
            // covered with turf and branches: the body darkens to the green of the ground
            if (state == RemainsState.Hidden)
                foreach (var r in GetComponentsInChildren<Renderer>())
                    foreach (var m in r.materials)
                        m.color = new Color(.3f, .38f, .22f);
            if (notify)
                GameSession.I.Notify(
                    Loc.F("n.remains", Loc.T("remains." + state), Influence.ToString("0.00")),
                    false,
                    transform.position
                );
        }
    }
}
