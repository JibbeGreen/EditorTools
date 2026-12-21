using System;
using System.Linq;
using System.Reflection;
using Greeny.Actors;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Greeny.Editor.CharacterDesigning.Actors
{
    /// <summary>
    /// The character's voice: which VoiceProfile it uses (shared profiles can be forked), how chatty it is, and every
    /// VoiceLine with its clips: ▶ plays a random clip, audio clips can be dropped on a line, missing lines show what
    /// they fall back to.
    /// </summary>
    [InitializeOnLoad]
    internal sealed class VoicePage : CharacterDesignerPage
    {
        static VoicePage() => Register(new VoicePage());

        public override string Id => "voice";
        public override string Title => "Voice";
        public override string Subtitle => "Voice actor and lines: screams, chatter, radio calls…";
        public override string IconName => "d_AudioSource Icon";
        public override int Order => 50;
        public override string FocusPreset => "Head";

        public override bool Supports(CharacterDesignerContext p_ctx) => ActorDesign.Config(p_ctx) != null;

        public override void OnHide(CharacterDesignerContext p_ctx) => AudioPreview.Stop();

        public override VisualElement Build(CharacterDesignerContext p_ctx)
        {
            var root = new VisualElement();
            CharacterConfig config = ActorDesign.Config(p_ctx);
            VisualElement sharedConfig = ActorDesign.SharedNotice(p_ctx, config, "config", () => ActorDesign.MakeConfigUnique(p_ctx));
            if (sharedConfig != null) root.Add(sharedConfig);

            SerializedObject configSo = p_ctx.Serialize(config);
            var profile = configSo.FindProperty("voice").objectReferenceValue as VoiceProfile;

            // ---- actor
            var actor = new DesignerCard("Voice actor", "The VoiceProfile this character speaks with.", "d_AudioSource Icon");
            var field = new ObjectField { objectType = typeof(VoiceProfile), allowSceneObjects = false, value = profile };
            field.RegisterValueChangedCallback(e =>
                p_ctx.Set(config, "voice", p => p.objectReferenceValue = e.newValue, ChangeKind.Structure));
            actor.Add(field);
            CharacterVoice voice = p_ctx.Find<CharacterVoice>();
            if (voice != null && new SerializedObject(voice).FindProperty("profileOverride")?.objectReferenceValue != null)
                actor.Add(DesignerUI.Notice("The CharacterVoice component overrides this profile on the prefab."));
            root.Add(actor);

            if (profile == null)
            {
                root.Add(DesignerUI.Hint("No voice: the character stays silent (no CharacterVoice is added at runtime)."));
                return root;
            }

            bool editable = p_ctx.IsTemplate || p_ctx.Owns(profile);
            if (!editable)
            {
                root.Add(DesignerUI.Notice($"{profile.name} is shared with other characters. Make a copy to change its lines.",
                    "Make unique", () =>
                    {
                        if (!p_ctx.Owns(config)) config = ActorDesign.MakeConfigUnique(p_ctx);
                        if (config == null) return;
                        VoiceProfile copy = p_ctx.Fork(profile, p_ctx.Session.Name + "Voice");
                        p_ctx.Set(config, "voice", p => p.objectReferenceValue = copy, ChangeKind.Structure);
                    }));
            }
            else if (p_ctx.IsTemplate && !p_ctx.Owns(profile))
            {
                root.Add(DesignerUI.Notice("Class template: this profile is shared by the class."));
            }

            SerializedObject so = p_ctx.Serialize(profile);

            // ---- delivery
            var delivery = new DesignerCard("Delivery", "Loudness and how often they chat.", "d_SceneViewAudio");
            foreach ((string path, string label) in new[] { ("volume", "Volume"), ("chatterInterval", "Chatter every (s)"),
                         ("chatterRadius", "Chatter radius"), ("greetingMemory", "Greeting memory (s)"),
                         ("chatterAfterGreeting", "Chat after greeting (s)") })
            {
                VisualElement f = p_ctx.Field(so, path, label);
                if (f != null) delivery.Add(f);
            }
            delivery.SetEnabled(editable);
            root.Add(delivery);

            // ---- lines
            var lines = new DesignerCard("Lines", "▶ plays a random clip. Drop audio clips on a line to add them.", "d_Profiler.Audio");
            SerializedProperty entries = so.FindProperty("lines");
            foreach (VoiceLine line in Enum.GetValues(typeof(VoiceLine)))
                lines.Add(LineRow(p_ctx, profile, entries, line, editable));
            root.Add(lines);
            return root;
        }

        private static int IndexOf(SerializedProperty p_entries, VoiceLine p_line)
        {
            for (int i = 0; i < p_entries.arraySize; i++)
                if (p_entries.GetArrayElementAtIndex(i).FindPropertyRelative("line").intValue == (int)p_line) return i;
            return -1;
        }

        private static VisualElement LineRow(CharacterDesignerContext p_ctx, VoiceProfile p_profile, SerializedProperty p_entries,
                                             VoiceLine p_line, bool p_editable)
        {
            int index = IndexOf(p_entries, p_line);
            SerializedProperty entry = index >= 0 ? p_entries.GetArrayElementAtIndex(index) : null;
            SerializedProperty clips = entry?.FindPropertyRelative("sound.clips");
            int clipCount = clips?.arraySize ?? 0;

            var row = new VisualElement();
            row.AddToClassList("cd-line");
            var head = new VisualElement();
            head.AddToClassList("cd-line-head");

            var play = DesignerUI.IconButton("d_PlayButton", "Play a random clip", () => Play(clips), "cd-line-play");
            play.SetEnabled(clipCount > 0);
            head.Add(play);
            head.Add(DesignerUI.Label(ObjectNames.NicifyVariableName(p_line.ToString()), "cd-line-name"));

            string status;
            Color color;
            if (entry != null && clipCount > 0) { status = clipCount == 1 ? "1 clip" : $"{clipCount} clips"; color = new Color(0.45f, 0.78f, 0.45f); }
            else if (entry != null) { status = "no clips"; color = new Color(0.9f, 0.65f, 0.3f); }
            else if (VoiceLines.TryGetFallback(p_line, out VoiceLine fallback) && IndexOf(p_entries, fallback) >= 0)
            { status = $"uses {ObjectNames.NicifyVariableName(fallback.ToString())}"; color = new Color(0.6f, 0.7f, 0.85f); }
            else { status = "silent"; color = new Color(0.55f, 0.55f, 0.58f); }
            head.Add(DesignerUI.Badge(status, color));
            row.Add(head);

            if (!p_editable)
            {
                row.AddToClassList("cd-line-locked");
                return row;
            }

            if (entry == null)
            {
                head.Add(DesignerUI.IconButton("d_Toolbar Plus", "Add this line", () => AddLine(p_ctx, p_profile, p_line, null), "cd-line-add"));
            }
            else
            {
                var details = new Foldout { text = "Clips & timing", value = false };
                details.AddToClassList("cd-line-details");
                foreach ((string path, string label) in new[] { ("sound.clips", "Clips"), ("cooldown", "Cooldown (s)"), ("chance", "Chance") })
                {
                    SerializedProperty p = entry.FindPropertyRelative(path);
                    if (p == null) continue;
                    var f = new PropertyField(p.Copy(), label);
                    f.BindProperty(p.Copy());
                    f.TrackPropertyValue(p.Copy(), _ => p_ctx.MarkChanged(ChangeKind.Data));
                    details.Add(f);
                }
                if (entry.FindPropertyRelative("sound.clipRefs")?.arraySize > 0)
                    details.Add(DesignerUI.Hint("Also has Addressable clip references (edit them on the profile)."));
                int i = index;
                details.Add(DesignerUI.Button("Remove line", () => RemoveLine(p_ctx, p_profile, i)));
                row.Add(details);
            }

            // Drop audio clips onto the row.
            row.RegisterCallback<DragUpdatedEvent>(_ =>
            {
                if (DragAndDrop.objectReferences.OfType<AudioClip>().Any())
                {
                    DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                    row.AddToClassList("cd-drop");
                }
            });
            row.RegisterCallback<DragLeaveEvent>(_ => row.RemoveFromClassList("cd-drop"));
            row.RegisterCallback<DragPerformEvent>(_ =>
            {
                row.RemoveFromClassList("cd-drop");
                AudioClip[] dropped = DragAndDrop.objectReferences.OfType<AudioClip>().ToArray();
                if (dropped.Length == 0) return;
                DragAndDrop.AcceptDrag();
                AddLine(p_ctx, p_profile, p_line, dropped);
            });
            return row;
        }

        private static void AddLine(CharacterDesignerContext p_ctx, VoiceProfile p_profile, VoiceLine p_line, AudioClip[] p_clips)
        {
            p_ctx.Session.Touch(p_profile);
            SerializedObject so = new(p_profile);
            if (IndexOf(so.FindProperty("lines"), p_line) < 0)
            {
                // A fresh entry keeps the class defaults (3D sound, 3 s cooldown); inserting through the
                // SerializedProperty would copy the last entry instead.
                FieldInfo field = typeof(VoiceProfile).GetField("lines", BindingFlags.NonPublic | BindingFlags.Instance);
                if (field?.GetValue(p_profile) is not System.Collections.Generic.List<VoiceLineEntry> list) return;
                Undo.RecordObject(p_profile, "Add voice line");
                list.Add(new VoiceLineEntry { line = p_line });
                EditorUtility.SetDirty(p_profile);
                so.Update();
            }
            if (p_clips != null)
            {
                SerializedProperty entries = so.FindProperty("lines");
                SerializedProperty clips = entries.GetArrayElementAtIndex(IndexOf(entries, p_line)).FindPropertyRelative("sound.clips");
                foreach (AudioClip clip in p_clips)
                {
                    clips.InsertArrayElementAtIndex(clips.arraySize);
                    clips.GetArrayElementAtIndex(clips.arraySize - 1).objectReferenceValue = clip;
                }
                so.ApplyModifiedProperties();
            }
            p_ctx.MarkChanged(ChangeKind.Structure);
        }

        private static void RemoveLine(CharacterDesignerContext p_ctx, VoiceProfile p_profile, int p_index)
        {
            SerializedObject so = p_ctx.Serialize(p_profile);
            so.FindProperty("lines").DeleteArrayElementAtIndex(p_index);
            so.ApplyModifiedProperties();
            p_ctx.MarkChanged(ChangeKind.Structure);
        }

        private static void Play(SerializedProperty p_clips)
        {
            if (p_clips == null || p_clips.arraySize == 0) return;
            var clip = p_clips.GetArrayElementAtIndex(UnityEngine.Random.Range(0, p_clips.arraySize)).objectReferenceValue as AudioClip;
            AudioPreview.Play(clip);
        }
    }

    /// <summary>Plays clips in the editor through UnityEditor.AudioUtil (internal).</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal static class AudioPreview
    {
        private static readonly Type s_audioUtil = typeof(AudioImporter).Assembly.GetType("UnityEditor.AudioUtil");

        public static void Play(AudioClip p_clip)
        {
            if (p_clip == null || s_audioUtil == null) return;
            Stop();
            MethodInfo play = s_audioUtil.GetMethod("PlayPreviewClip", BindingFlags.Static | BindingFlags.Public,
                                                    null, new[] { typeof(AudioClip), typeof(int), typeof(bool) }, null);
            play?.Invoke(null, new object[] { p_clip, 0, false });
        }

        public static void Stop() =>
            s_audioUtil?.GetMethod("StopAllPreviewClips", BindingFlags.Static | BindingFlags.Public)?.Invoke(null, null);
    }
}
