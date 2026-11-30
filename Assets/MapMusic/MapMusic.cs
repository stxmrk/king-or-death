using UnityEngine;
using UnityEngine.SceneManagement;

namespace KingOrDeath
{
    // Use the shell's crossfade, music volume and voice ducking for the supplied tracks.
    [DefaultExecutionOrder(100)]
    public sealed class MapMusic : MonoBehaviour
    {
        const string MenuTrack = "kod_age_of_legends";
        const string PeaceTrack = "kod_brotherhood_of_stone";
        const float PeaceDelay = 12f;
        const float TransitionLead = 2.5f;

        static readonly string[] BattleTracks =
        {
            "kod_legacy_of_ancient_kings",
            "kod_the_last_kingdom"
        };

        static int nextBattleTrack;
        readonly AudioClip[] battleClips = new AudioClip[BattleTracks.Length];
        GameSession session;
        float fightTimeRemaining;
        double nextTrackAt;
        bool playingBattle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register()
        {
            nextBattleTrack = 0;
            SceneManager.sceneLoaded -= Install;
            SceneManager.sceneLoaded += Install;
        }

        static void Install(Scene scene, LoadSceneMode mode)
        {
            if (RuntimeVerification.Active || mode != LoadSceneMode.Single)
                return;

            var session = GameSession.I;
            if (scene.name != MainMenu.MenuScene && (!session || session.gameObject.scene != scene))
                return;

            var host = new GameObject("Map music");
            SceneManager.MoveGameObjectToScene(host, scene);
            host.AddComponent<MapMusic>().session = session && session.gameObject.scene == scene ? session : null;
        }

        void Start()
        {
            // MainMenu and Hud have already initialized the shared audio sources.
            if (!session)
            {
                PlayIfAvailable(MenuTrack);
                return;
            }

            PlayIfAvailable(PeaceTrack);
            for (int i = 0; i < BattleTracks.Length; i++)
                battleClips[i] = Resources.Load<AudioClip>("Audio/" + BattleTracks[i]);

            Unit.Damaged += UnitHit;
            Building.Damaged += BuildingHit;
        }

        void OnDestroy()
        {
            Unit.Damaged -= UnitHit;
            Building.Damaged -= BuildingHit;
        }

        static void PlayIfAvailable(string track)
        {
            if (Resources.Load<AudioClip>("Audio/" + track))
                UiAudio.Music(track);
        }

        void UnitHit(Unit unit, float damage)
        {
            if (unit && unit.gameObject.scene == gameObject.scene)
                RegisterHit(unit.faction, damage);
        }

        void BuildingHit(Building building, float damage)
        {
            if (building && building.gameObject.scene == gameObject.scene)
                RegisterHit(building.owner, damage);
        }

        void RegisterHit(Faction faction, float damage)
        {
            if (damage > 0 && (faction == Faction.Player || faction == Faction.Enemy))
                fightTimeRemaining = PeaceDelay;
        }

        void LateUpdate()
        {
            // Results screen owns the music once the match has ended.
            if (!session || session.outcome != Outcome.Playing || Time.timeScale <= 0)
                return;

            if (fightTimeRemaining > 0)
            {
                if (!playingBattle || AudioSettings.dspTime >= nextTrackAt)
                    PlayNextBattleTrack();
                fightTimeRemaining -= Time.unscaledDeltaTime;
            }
            else if (playingBattle)
            {
                playingBattle = false;
                UiAudio.Music(Resources.Load<AudioClip>("Audio/" + PeaceTrack) ? PeaceTrack : "music_match");
            }
        }

        void PlayNextBattleTrack()
        {
            for (int i = 0; i < BattleTracks.Length; i++)
            {
                int track = nextBattleTrack;
                nextBattleTrack = (track + 1) % BattleTracks.Length;
                var clip = battleClips[track];
                if (!clip)
                    continue;

                UiAudio.Music(BattleTracks[track]);
                playingBattle = true;
                nextTrackAt = AudioSettings.dspTime + Mathf.Max(1f, clip.length - TransitionLead);
                return;
            }
        }
    }
}
