using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace KingOrDeath
{
    // Mission briefing over the paused match: scenario art, the narrator reading brief.text, the text typed in step
    // with the voice. The not-yet-typed tail stays in the label as transparent rich text, so lines never re-wrap.
    public class BriefingView
    {
        const float VoiceDelay = .9f;
        string voice = "vo_briefing",
            textKey = "brief.text";
        readonly VisualElement root,
            art;
        readonly Label text;
        readonly Action begin;
        string full;
        float started,
            duration;

        public bool Active { get; private set; }

        public BriefingView(VisualElement root, Action begin)
        {
            this.root = root;
            this.begin = begin;
            art = root.Q(className: "briefing-art");
            text = root.Q<Label>("briefingText");
            text.enableRichText = true;
            root.Q<Button>("briefingStart").clicked += Finish;
            root.AddToClassList("hidden");
            // a level's Story brings its own chapter, title, goals, art, text and voice
            var story = GameSession.I ? GameSession.I.story : null;
            if (!story)
                return;
            root.Q<Label>(className: "briefing-chapter").userData = story.chapterKey;
            root.Q<Label>(className: "briefing-title").userData = story.titleKey;
            int i = 0;
            root.Query(className: "briefing-goal").ForEach(goal =>
            {
                var label = goal.Q<Label>();
                if (label != null && i < story.goalKeys.Length)
                    label.userData = story.goalKeys[i];
                i++;
            });
            art.AddToClassList(story.art);
            textKey = story.briefingKey;
            voice = story.voice;
            Loc.Apply(root);
        }

        public void Show()
        {
            Active = true;
            full = Loc.T(textKey);
            float length = string.IsNullOrEmpty(voice) ? 0 : UiAudio.VoiceLength(voice);
            duration = length > 0 ? length * .97f : full.Length * .045f;
            started = Time.unscaledTime + VoiceDelay;
            if (length > 0)
                UiAudio.Voice(voice, VoiceDelay);
            UiFx.Reveal(root);
            art.schedule.Execute(() => art.AddToClassList("art--drift")).StartingIn(100);
            Update();
            root.Q<Button>("briefingStart").Focus();
        }

        public void Update()
        {
            if (!Active)
                return;
            float t = Mathf.Clamp01((Time.unscaledTime - started) / duration);
            int n = Mathf.RoundToInt(full.Length * t);
            text.text = n >= full.Length ? full : full.Substring(0, n) + "<alpha=#00>" + full.Substring(n);
        }

        public void Finish()
        {
            if (!Active)
                return;
            Active = false;
            UiAudio.StopVoice();
            root.AddToClassList("hidden");
            begin();
        }
    }
}
