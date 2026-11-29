using System.Collections.Generic;
using UnityEngine;

namespace StrategyEnv
{
    /// <summary>Метка поставленного здания: помнит определение и занятые клетки (чтобы снести).</summary>
    public class PlacedBuilding : MonoBehaviour
    {
        public BuildingDefinition definition;
        public Vector2 center;
        public float yaw;
        public List<Vector2Int> cells = new List<Vector2Int>();

        public void Demolish(BuildGrid grid)
        {
            if (grid != null) grid.SetOccupied(cells, false);
            Destroy(gameObject);
        }

        void OnDrawGizmosSelected()
        {
            if (definition == null) return;
            Gizmos.color = Color.cyan;
            Gizmos.matrix = Matrix4x4.TRS(transform.position, Quaternion.Euler(0f, yaw, 0f), Vector3.one);
            Gizmos.DrawWireCube(new Vector3(0, 1f, 0), new Vector3(definition.footprint.x, 2f, definition.footprint.y));
        }
    }
}
