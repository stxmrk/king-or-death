using UnityEngine;

namespace KingOrDeath
{
    // An arrow in flight: arcs to the target over its flight time and deals damage on arrival if the target is
    // still there. Archers and towers shoot these.
    public class Projectile : MonoBehaviour
    {
        Unit unit,
            shooter;
        Building building;
        Vector3 from,
            to;
        float damage,
            born,
            flight;

        public static void Shoot(Vector3 from, Unit unit, Building building, float damage, Unit shooter = null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(go.GetComponent<Collider>());
            go.name = "Arrow";
            go.transform.localScale = new Vector3(.06f, .06f, .9f);
            go.GetComponent<Renderer>().sharedMaterial = ModelFactory.Material(new Color(.35f, .27f, .18f));
            var p = go.AddComponent<Projectile>();
            p.from = from;
            p.unit = unit;
            p.shooter = shooter;
            p.building = building;
            p.damage = damage;
            p.born = Time.time;
            p.to = p.Target();
            p.flight = Mathf.Clamp(Vector3.Distance(from, p.to) / 22, .2f, .8f);
            go.transform.position = from;
        }

        Vector3 Target() =>
            unit ? unit.transform.position + Vector3.up * 1.1f
            : building ? building.transform.position + Vector3.up * 1.5f
            : to;

        void Update()
        {
            to = Target();
            float t = (Time.time - born) / flight;
            var p = Vector3.Lerp(from, to, t) + Vector3.up * Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI) * Vector3.Distance(from, to) * .15f;
            if (p != transform.position)
                transform.rotation = Quaternion.LookRotation(p - transform.position);
            transform.position = p;
            if (t < 1)
                return;
            if (unit)
                unit.Damage(damage, shooter);
            else if (building)
                building.Damage(damage);
            Destroy(gameObject);
        }
    }
}
