using UnityEngine;

namespace StrategyEnv
{
    public enum WaterRule
    {
        /// <summary>Только суша: любая точка под водой — запрет.</summary>
        LandOnly,
        /// <summary>Водяная мельница: корпус на суше, колесо (локальная сторона +X) должно стоять в воде.</summary>
        ShoreWheel,
    }

    [CreateAssetMenu(menuName = "StrategyEnv/Building Definition", fileName = "NewBuilding")]
    public class BuildingDefinition : ScriptableObject
    {
        [Header("Общее")]
        public string displayName = "Здание";
        public GameObject prefab;

        [Header("Размер (метры, X = ширина, Z = глубина; фасад смотрит в +Z)")]
        public Vector2 footprint = new Vector2(7f, 9f);
        [Tooltip("Куда выходит дверь/вход (локальная точка), для будущих юнитов")]
        public Vector3 entrance = new Vector3(0f, 0f, 5f);

        [Header("Размещение")]
        [Tooltip("Привязка к сетке по умолчанию. Клавишей G можно переключать на свободную постановку.")]
        public bool snapToGrid = true;
        [Tooltip("Шаг поворота по кнопке R (в сеточном режиме всегда 90, чтобы совпадали клетки)")]
        public float rotationStep = 90f;

        [Header("Ограничения ландшафта")]
        public float maxSlopeDegrees = 10f;
        [Tooltip("Максимальный перепад высот под зданием, м (больше — не вписывается без земляных работ)")]
        public float maxHeightDelta = 1.6f;
        public WaterRule waterRule = WaterRule.LandOnly;
        [Tooltip("Запрещённые слои земли (имена TerrainLayer): скала, снег, болото и т.д.")]
        public string[] forbiddenLayers = { "cliff_rock", "snow", "mud_swamp", "iron_ore", "quarry_stone", "scree" };
        [Range(0f, 1f)] public float forbiddenWeight = 0.45f;
        [Tooltip("Запас от воды, м (чтобы не строить вплотную к кромке)")]
        public float waterClearance = 0.6f;

        [Header("Земляные работы")]
        public bool flattenTerrain = true;
        public float flattenPadding = 2.5f;
        public bool clearGrassDetails = true;

        [Header("Мельница (WaterRule.ShoreWheel)")]
        public float wheelProbeDistance = 1.8f;
        [Range(0f, 1f)] public float wheelWaterFraction = 0.6f;
        public float wheelMaxDepth = 1.8f;
    }
}
