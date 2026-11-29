using System.Collections.Generic;
using UnityEngine;

namespace StrategyEnv
{
    /// <summary>
    /// Сетка занятости. Клетка по умолчанию 1 м. Здания могут ставиться как «по клеткам» (с привязкой),
    /// так и свободно под любым углом — в обоих случаях они занимают клетки, поэтому пересечься не могут.
    /// </summary>
    public class BuildGrid : MonoBehaviour
    {
        public float cellSize = 1f;
        public Vector2 origin = Vector2.zero;
        public Vector2 worldSize = new Vector2(512f, 512f);

        bool[,] occupied;
        int nx, nz;

        void Awake() { Rebuild(); }

        public void Rebuild()
        {
            nx = Mathf.CeilToInt(worldSize.x / cellSize);
            nz = Mathf.CeilToInt(worldSize.y / cellSize);
            occupied = new bool[nx, nz];
        }

        public int CellsX { get { return nx; } }
        public int CellsZ { get { return nz; } }

        public Vector2Int WorldToCell(float x, float z)
        {
            return new Vector2Int(Mathf.FloorToInt((x - origin.x) / cellSize), Mathf.FloorToInt((z - origin.y) / cellSize));
        }

        public Vector2 CellCenter(int cx, int cz)
        {
            return new Vector2(origin.x + (cx + 0.5f) * cellSize, origin.y + (cz + 0.5f) * cellSize);
        }

        /// <summary>Привязка центра к клеткам: нечётный размер — центр клетки, чётный — узел сетки.</summary>
        public Vector2 SnapCenter(Vector2 p, Vector2 footprintRotated)
        {
            return new Vector2(SnapAxis(p.x - origin.x, footprintRotated.x) + origin.x,
                               SnapAxis(p.y - origin.y, footprintRotated.y) + origin.y);
        }

        float SnapAxis(float v, float size)
        {
            int cells = Mathf.Max(1, Mathf.RoundToInt(size / cellSize));
            if (cells % 2 == 1) return (Mathf.Floor(v / cellSize) + 0.5f) * cellSize;
            return Mathf.Round(v / cellSize) * cellSize;
        }

        /// <summary>Клетки, которые покрывает прямоугольник (с центром, размером и поворотом вокруг Y).</summary>
        public void CellsOfRect(Vector2 center, Vector2 size, float yawDeg, List<Vector2Int> result)
        {
            result.Clear();
            float rad = yawDeg * Mathf.Deg2Rad;
            float c = Mathf.Cos(rad), s = Mathf.Sin(rad);
            float hx = size.x * 0.5f, hz = size.y * 0.5f;
            // габарит повёрнутого прямоугольника
            float ex = Mathf.Abs(c) * hx + Mathf.Abs(s) * hz;
            float ez = Mathf.Abs(s) * hx + Mathf.Abs(c) * hz;
            Vector2Int a = WorldToCell(center.x - ex, center.y - ez);
            Vector2Int b = WorldToCell(center.x + ex, center.y + ez);
            float tol = cellSize * 0.5f - 0.02f;   // чуть меньше половины клетки: ровно выровненный прямоугольник не «зацепит» соседей
            for (int ix = a.x; ix <= b.x; ix++)
            {
                for (int iz = a.y; iz <= b.y; iz++)
                {
                    Vector2 cc = CellCenter(ix, iz) - center;
                    // мировые -> локальные координаты здания (обратный поворот вокруг Y)
                    float lx = cc.x * c - cc.y * s;
                    float lz = cc.x * s + cc.y * c;
                    if (Mathf.Abs(lx) <= hx + tol && Mathf.Abs(lz) <= hz + tol) result.Add(new Vector2Int(ix, iz));
                }
            }
        }

        public bool InRange(Vector2Int c) { return c.x >= 0 && c.y >= 0 && c.x < nx && c.y < nz; }
        public bool IsOccupied(Vector2Int c) { return !InRange(c) || occupied[c.x, c.y]; }

        public bool AreFree(List<Vector2Int> cells)
        {
            for (int i = 0; i < cells.Count; i++) if (IsOccupied(cells[i])) return false;
            return true;
        }

        public void SetOccupied(List<Vector2Int> cells, bool value)
        {
            for (int i = 0; i < cells.Count; i++) if (InRange(cells[i])) occupied[cells[i].x, cells[i].y] = value;
        }

        void OnDrawGizmosSelected()
        {
            if (occupied == null) return;
            Gizmos.color = new Color(1f, 0.3f, 0.2f, 0.35f);
            for (int ix = 0; ix < nx; ix++)
                for (int iz = 0; iz < nz; iz++)
                    if (occupied[ix, iz])
                    {
                        Vector2 c = CellCenter(ix, iz);
                        Gizmos.DrawCube(new Vector3(c.x, 0.5f, c.y), new Vector3(cellSize, 0.05f, cellSize));
                    }
        }
    }
}
