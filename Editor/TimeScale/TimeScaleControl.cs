using System;
using UnityEditor;
using UnityEngine;
#if GREENY_CORE
using Greeny.Core;
#endif

namespace Greeny.Editor
{
    /// <summary>
    /// The game speed picked in the main toolbar. Kept until Unity restarts, and only applied in Play mode: writing
    /// <see cref="Time.timeScale"/> in edit mode would change the project's Time settings.
    /// <para>
    /// With Greeny Core installed it is one more <c>TimeManager</c> request, so it multiplies with the game's own slow
    /// motion and never overrides a pause.
    /// </para>
    /// </summary>
    [InitializeOnLoad]
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class TimeScaleControl
    {
        public const float MaxScale = 10f;

        const string SessionKey = "Greeny.TimeScale.Scale";

        static float s_scale;
#if GREENY_CORE
        static TimeScaleHandle s_handle;
#else
        static bool s_applied;
#endif

        /// <summary>Raised after <see cref="Scale"/> changed.</summary>
        public static event Action Changed;

        static TimeScaleControl()
        {
            s_scale = SessionState.GetFloat(SessionKey, 1f);
            EditorApplication.update += OnUpdate;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        /// <summary>The chosen speed (0 to <see cref="MaxScale"/>, 1 = normal).</summary>
        public static float Scale
        {
            get => s_scale;
            set
            {
                float scale = Mathf.Clamp(value, 0f, MaxScale);
                if (Mathf.Approximately(scale, 1f)) scale = 1f;
                if (scale == s_scale) return;

                s_scale = scale;
                SessionState.SetFloat(SessionKey, scale);
                if (EditorApplication.isPlaying) Apply();
                Changed?.Invoke();
            }
        }

        /// <summary>True at normal speed.</summary>
        public static bool IsDefault => s_scale == 1f;

        static void OnPlayModeStateChanged(PlayModeStateChange p_state)
        {
            if (p_state == PlayModeStateChange.ExitingPlayMode) Release();
        }

#if GREENY_CORE
        // Applies the speed when play starts, and again after TimeManager.ReleaseAll (loading a save, quitting to the menu).
        static void OnUpdate()
        {
            if (IsDefault || s_handle is { IsActive: true }) return;
            // isPlayingOrWillChangePlaymode is already false while exiting, so a released handle isn't requested again.
            if (EditorApplication.isPlaying && EditorApplication.isPlayingOrWillChangePlaymode) Apply();
        }

        static void Apply()
        {
            if (IsDefault) Release();
            else if (s_handle is { IsActive: true }) s_handle.Scale = s_scale;
            else s_handle = TimeManager.Request("Editor Toolbar", s_scale);
        }

        static void Release()
        {
            s_handle?.Dispose();
            s_handle = null;
        }
#else
        static void OnUpdate()
        {
            if (IsDefault || s_applied) return;
            if (EditorApplication.isPlaying && EditorApplication.isPlayingOrWillChangePlaymode) Apply();
        }

        static void Apply()
        {
            Time.timeScale = s_scale;
            s_applied = true;
        }

        static void Release()
        {
            if (s_applied) Time.timeScale = 1f;
            s_applied = false;
        }
#endif
    }
}
