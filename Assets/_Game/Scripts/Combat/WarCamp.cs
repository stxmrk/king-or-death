using System.Collections.Generic;
using UnityEngine;

namespace KingOrDeath
{
    // An enemy camp on its main building: keeps a guard at home and, once started (by time or by the story),
    // sends growing waves at the player's keep on an attack move. A wave is beaten when all its raiders are dead.
    public class WarCamp : MonoBehaviour
    {
        [Tooltip("Start waves by themselves at this match time; 0 waits for StartWaves (the story).")]
        public float autoStart;
        public float firstDelay = 90,
            interval = 150;
        public int firstSize = 4,
            growth = 2,
            maxSize = 14,
            guards = 6;

        [Tooltip("Every Nth raider is an archer.")]
        public int archerEvery = 3;
        public Transform gate;
        public string raiderTitle = "Ashen raider",
            archerTitle = "Ashen archer";

        public bool started;
        public int wavesSent,
            wavesBeaten;
        public float nextWave;
        public readonly List<Unit> wave = new List<Unit>();
        Building hall;

        Vector3 Gate => gate ? gate.position : transform.position + Vector3.back * 10;

        void Start()
        {
            hall = GetComponent<Building>();
            if (!GameSession.I.Loaded) // a save brings its own units
                for (int i = 0; i < guards; i++)
                {
                    var p = Gate + Quaternion.Euler(0, i * 360f / Mathf.Max(1, guards), 0) * Vector3.forward * 4;
                    var u = Spawn(i, p);
                    u.GetComponent<CombatAgent>().rally = Level.Ground(p);
                }
        }

        Unit Spawn(int i, Vector3 p)
        {
            bool archer = archerEvery > 0 && i % archerEvery == archerEvery - 1;
            return WorldBuilder.SpawnUnit(archer ? UnitKind.Archer : UnitKind.Swordsman, Faction.Enemy, p, archer ? archerTitle : raiderTitle);
        }

        // Story hook (UnityEvent): the first wave comes firstDelay seconds later.
        public void StartWaves()
        {
            if (started)
                return;
            started = true;
            nextWave = GameSession.I.playTime + firstDelay;
        }

        public void SendWave()
        {
            var target = GameSession.I.keep ? GameSession.I.keep.transform.position : Vector3.zero;
            int size = Mathf.Min(maxSize, firstSize + growth * wavesSent);
            wave.Clear();
            for (int i = 0; i < size; i++)
            {
                var u = Spawn(i, Gate + new Vector3((i % 4 - 1.5f) * 1.8f, 0, -(i / 4) * 1.8f));
                u.Move(target + new Vector3((i % 4 - 1.5f) * 2, 0, (i / 4) * 2), true);
                wave.Add(u);
            }
            wavesSent++;
            nextWave = GameSession.I.playTime + interval;
            GameSession.I.Notify(Loc.F("n.wave", size), true, Gate);
            GameSession.I.Announce("ann.raid", Loc.T("ann.wave.sub"), "unit_ashen");
        }

        void Update()
        {
            if (!hall)
            {
                // the hall is razed: no more waves
                enabled = false;
                return;
            }
            var g = GameSession.I;
            if (!started && autoStart > 0 && g.playTime >= autoStart)
                StartWaves();
            if (wave.Count > 0)
            {
                wave.RemoveAll(u => !u);
                if (wave.Count == 0)
                {
                    wavesBeaten++;
                    g.Notify(Loc.T("n.wave.beaten"), false, g.keep ? g.keep.transform.position : (Vector3?)null);
                }
            }
            if (started && g.playTime >= nextWave)
                SendWave();
        }
    }
}
