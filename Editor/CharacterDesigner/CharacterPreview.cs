using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Greeny.Editor.CharacterDesigning
{
    /// <summary>
    /// The 3D stage in the middle of the Character Designer: a look-only copy of the character
    /// (<see cref="PreviewCopy"/>) on a floor disc, lit by key/fill/rim lights, with an orbit camera.
    /// Left/right drag orbits, middle drag (or Alt+left) pans, the wheel zooms toward the cursor. Focus presets ease
    /// the camera to parts of the body. Repaints only while something moves.
    /// </summary>
    public sealed class CharacterPreview : VisualElement, IDisposable
    {
        private const float Fov = 26f;
        private const float MinDistance = 0.25f;
        private const float MaxDistance = 80f;
        private static readonly Color s_background = new(0.115f, 0.118f, 0.13f, 1f);

        private readonly IMGUIContainer _imgui;
        private PreviewRenderUtility _util;
        private GameObject _stage;     // inactive while copies are built, active otherwise
        private GameObject _instance;
        private GameObject _source;
        private Light _rim;
        private Mesh _floorMesh;
        private Material _floorMaterial;
        private Texture2D _vignette;
        private readonly Dictionary<Transform, Transform> _map = new();
        private PlayableGraph _poseGraph;
        private AnimationClipPlayable _poseClip;

        // Camera: current values ease toward targets.
        private float _yaw = 155f, _pitch = 8f, _distance = 3f;
        private Vector3 _pivot = new(0f, 1f, 0f);
        private float _tYaw = 155f, _tPitch = 8f, _tDistance = 3f;
        private Vector3 _tPivot = new(0f, 1f, 0f);
        private bool _dragging;
        private bool _rebuildQueued;
        private double _lastTime;

        private Bounds _bounds = new(Vector3.up, Vector3.one * 2f);

        /// <summary>Called inside the preview camera each GUI event, for Handles (Handles.SetCamera is done).</summary>
        public event Action<CharacterPreview> DrawHandles;
        /// <summary>After the preview copy is rebuilt, for extensions to dress it.</summary>
        public event Action<CharacterPreview> Rebuilt;

        public CharacterPreview()
        {
            AddToClassList("cd-preview");
            _imgui = new IMGUIContainer(OnGUI) { focusable = true };
            _imgui.AddToClassList("cd-preview-gui");
            _imgui.style.flexGrow = 1f;
            Add(_imgui);

            RegisterCallback<AttachToPanelEvent>(_ => EditorApplication.update += Tick);
            RegisterCallback<DetachFromPanelEvent>(_ => EditorApplication.update -= Tick);
            AssemblyReloadEvents.beforeAssemblyReload += Dispose;
        }

        // ------------------------------------------------------------------ public API

        /// <summary>What the copy is made from (the session's editable root).</summary>
        public GameObject Source => _source;
        /// <summary>The look-only copy (null when no character is shown).</summary>
        public GameObject Instance => _instance;
        public Camera Camera => _util?.camera;
        /// <summary>World bounds of the copy's renderers.</summary>
        public Bounds Bounds => _bounds;
        public bool Turntable { get; set; }
        /// <summary>The animation clips the pose menu offers.</summary>
        public IReadOnlyList<AnimationClip> Poses { get; private set; } = Array.Empty<AnimationClip>();
        public AnimationClip Pose { get; private set; }
        /// <summary>Normalized time sampled in the pose clip.</summary>
        public float PoseTime { get; private set; } = 0.25f;
        /// <summary>Loops the pose clip, advancing <see cref="PoseTime"/> in real time.</summary>
        public bool Playing { get; set; }
        /// <summary>Raised while playing, with the new normalized time (for a scrub slider).</summary>
        public event Action<float> PoseTimeAdvanced;

        /// <summary>Shows <paramref name="p_source"/> (a prefab's contents or asset), rebuilding the copy now.</summary>
        public void SetSource(GameObject p_source, bool p_frame)
        {
            _source = p_source;
            Pose = null;
            Rebuild();
            if (p_frame) Focus(CharacterDesignerProfile.Active.focusPresets.FirstOrDefault()?.name, true);
        }

        /// <summary>Rebuilds the copy on the next tick (coalesces bursts of edits, e.g. dragging a colour).</summary>
        public void RequestRebuild() => _rebuildQueued = true;

        /// <summary>The preview copy of a transform of the edited character (null when not found).</summary>
        public Transform ToPreview(Transform p_source) =>
            p_source != null && _map.TryGetValue(p_source, out Transform t) ? t : null;

        public void Repaint() => _imgui.MarkDirtyRepaint();

        /// <summary>Eases the camera to a focus preset of the profile (null = the whole character).</summary>
        public void Focus(string p_preset, bool p_instant = false)
        {
            CharacterDesignerProfile.FocusPreset preset = CharacterDesignerProfile.Active.focusPresets
                .FirstOrDefault(p => p.name == p_preset);
            (Vector3 center, float radius) = Resolve(preset);
            Focus(center, radius, p_instant);
        }

        /// <summary>Eases the camera to frame a sphere.</summary>
        public void Focus(Vector3 p_center, float p_radius, bool p_instant = false)
        {
            _tPivot = p_center;
            _tDistance = Mathf.Clamp(FrameDistance(p_radius), MinDistance, MaxDistance);
            if (p_instant) SnapCamera();
            Repaint();
        }

        /// <summary>Eases the camera's orbit angles (degrees; pitch 90 = straight down).</summary>
        public void SetAngles(float p_yaw, float p_pitch)
        {
            _tYaw = p_yaw;
            _tPitch = Mathf.Clamp(p_pitch, -40f, 85f);
            Repaint();
        }

        public void ResetView()
        {
            _tYaw = 155f;
            _tPitch = 8f;
            Focus(CharacterDesignerProfile.Active.focusPresets.FirstOrDefault()?.name);
        }

        public void SetPose(AnimationClip p_clip, float p_normalizedTime)
        {
            Pose = p_clip;
            PoseTime = p_normalizedTime;
            ApplyPose();
            Repaint();
        }

        /// <summary>Renders the current view to a new square texture (caller owns it).</summary>
        public Texture2D Capture(int p_size, string p_focusPreset = null)
        {
            if (!EnsureUtil() || _instance == null) return null;
            (float yaw, float pitch, float dist, Vector3 pivot) = (_yaw, _pitch, _distance, _pivot);
            if (p_focusPreset != null)
            {
                (Vector3 center, float radius) = Resolve(CharacterDesignerProfile.Active.focusPresets
                    .FirstOrDefault(p => p.name == p_focusPreset));
                _pivot = center;
                _distance = FrameDistance(radius);
                _yaw = 165f;
                _pitch = 4f;
            }
            _util.BeginStaticPreview(new Rect(0f, 0f, p_size, p_size));
            RenderScene(1f);
            Texture2D tex = _util.EndStaticPreview();
            (_yaw, _pitch, _distance, _pivot) = (yaw, pitch, dist, pivot);
            return tex;
        }

        public void Dispose()
        {
            AssemblyReloadEvents.beforeAssemblyReload -= Dispose;
            EditorApplication.update -= Tick;
            ClearInstance();
            if (_util != null) _util.Cleanup();
            _util = null;
            _stage = null;
            if (_floorMaterial != null) Object.DestroyImmediate(_floorMaterial);
            if (_vignette != null) Object.DestroyImmediate(_vignette);
            if (_floorTexture != null) Object.DestroyImmediate(_floorTexture);
        }

        // ------------------------------------------------------------------ building

        private bool EnsureUtil()
        {
            if (_util != null) return true;
            _util = new PreviewRenderUtility();
            Camera cam = _util.camera;
            cam.fieldOfView = Fov;
            cam.nearClipPlane = 0.02f;
            cam.farClipPlane = 250f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = s_background;

            _util.lights[0].intensity = 2.1f;
            _util.lights[0].color = new Color(1f, 0.96f, 0.9f);
            _util.lights[0].transform.rotation = Quaternion.Euler(35f, 140f, 0f);
            _util.lights[1].intensity = 0.9f;
            _util.lights[1].color = new Color(0.75f, 0.82f, 1f);
            _util.lights[1].transform.rotation = Quaternion.Euler(15f, 250f, 0f);
            _util.ambientColor = new Color(0.45f, 0.46f, 0.5f);

            var rimGo = new GameObject("Rim Light") { hideFlags = HideFlags.HideAndDontSave };
            _rim = rimGo.AddComponent<Light>();
            _rim.type = LightType.Directional;
            _rim.intensity = 1.1f;
            _rim.color = new Color(0.95f, 0.8f, 0.55f);
            rimGo.transform.rotation = Quaternion.Euler(20f, -20f, 0f);
            _util.AddSingleGO(rimGo);

            _stage = new GameObject("Stage") { hideFlags = HideFlags.HideAndDontSave };
            _util.AddSingleGO(_stage);
            return true;
        }

        private void Rebuild()
        {
            _rebuildQueued = false;
            ClearInstance();
            if (_source == null || !EnsureUtil()) { Repaint(); return; }

            _stage.SetActive(false);
            _instance = PreviewCopy.Create(_source, _stage.transform, _map);
            _stage.SetActive(true);

            Poses = CollectPoses();
            if (Pose == null)
            {
                string wanted = CharacterDesignerProfile.Active.defaultPose;
                Pose = string.IsNullOrEmpty(wanted) ? null
                    : Poses.FirstOrDefault(c => c.name.IndexOf(wanted, StringComparison.OrdinalIgnoreCase) >= 0);
            }
            ApplyPose();

            try { Rebuilt?.Invoke(this); }
            catch (Exception e) { Debug.LogException(e); }

            _bounds = ComputeBounds();
            Repaint();
        }

        private void ClearInstance()
        {
            if (_poseGraph.IsValid()) _poseGraph.Destroy();
            if (_instance != null) Object.DestroyImmediate(_instance);
            _instance = null;
            _map.Clear();
        }

        private List<AnimationClip> CollectPoses()
        {
            Animator animator = _instance != null ? _instance.GetComponentInChildren<Animator>(true) : null;
            RuntimeAnimatorController controller = animator != null ? animator.runtimeAnimatorController : null;
            if (controller == null) return new List<AnimationClip>();
            return controller.animationClips.Where(c => c != null).Distinct()
                .OrderBy(c => c.name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private void ApplyPose()
        {
            if (_poseGraph.IsValid()) _poseGraph.Destroy();
            if (_instance == null || Pose == null) return;
            Animator animator = _instance.GetComponentInChildren<Animator>(true);
            if (animator == null) return;
            animator.enabled = true;
            _poseGraph = PlayableGraph.Create("Character Designer Pose");
            _poseGraph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var output = AnimationPlayableOutput.Create(_poseGraph, "Pose", animator);
            _poseClip = AnimationClipPlayable.Create(_poseGraph, Pose);
            _poseClip.SetApplyFootIK(false);
            _poseClip.SetTime(Pose.length * PoseTime);
            output.SetSourcePlayable(_poseClip);
            _poseGraph.Evaluate();
        }

        /// <summary>Plays the pose clip forward (looping) while <see cref="Playing"/>.</summary>
        private void AdvancePose(float p_dt)
        {
            if (!Playing || Pose == null || !_poseGraph.IsValid() || Pose.length <= 0f) return;
            PoseTime = Mathf.Repeat(PoseTime + p_dt / Pose.length, 1f);
            _poseClip.SetTime(Pose.length * PoseTime);
            _poseGraph.Evaluate();
            PoseTimeAdvanced?.Invoke(PoseTime);
            Repaint();
        }

        private Bounds ComputeBounds()
        {
            Renderer[] renderers = _instance != null ? _instance.GetComponentsInChildren<Renderer>(false) : Array.Empty<Renderer>();
            bool any = false;
            var bounds = new Bounds();
            foreach (Renderer r in renderers)
            {
                if (!r.enabled || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                if (!any) { bounds = r.bounds; any = true; }
                else bounds.Encapsulate(r.bounds);
            }
            return any ? bounds : new Bounds(Vector3.up, Vector3.one * 2f);
        }

        /// <summary>Centre + radius for a focus preset.</summary>
        private (Vector3, float) Resolve(CharacterDesignerProfile.FocusPreset p_preset)
        {
            Bounds b = _bounds;
            float height = Mathf.Max(0.2f, b.size.y);
            if (p_preset == null || p_preset.radius <= 0f)
                return (b.center, Mathf.Max(0.3f, Mathf.Max(b.extents.y, b.extents.x) * 1.18f));

            var points = new List<Vector3>();
            float extent = 0f;
            if (_instance != null)
            {
                foreach (string name in p_preset.transforms)
                {
                    if (string.IsNullOrEmpty(name)) continue;
                    // "Model/Head" = a path from the root; "Head" = the first transform with that name.
                    Transform t = name.Contains('/') ? _instance.transform.Find(name)
                        : CharacterDesignerSession.FindDeep(_instance.transform, name);
                    if (t == null) continue;
                    if (t.TryGetComponent(out Renderer r) && r.enabled)
                    {
                        points.Add(r.bounds.center);
                        extent = Mathf.Max(extent, r.bounds.extents.magnitude);
                    }
                    else points.Add(t.position);
                }
            }
            Vector3 center = points.Count > 0
                ? points.Aggregate(Vector3.zero, (a, p) => a + p) / points.Count
                : new Vector3(b.center.x, b.min.y + height * p_preset.heightFraction, b.center.z);
            float radius = Mathf.Max(height * p_preset.radius, extent * 0.9f);
            return (center, radius);
        }

        private static float FrameDistance(float p_radius) => p_radius / Mathf.Sin(Fov * 0.5f * Mathf.Deg2Rad) * 0.92f;

        // ------------------------------------------------------------------ camera

        private void SnapCamera()
        {
            _yaw = _tYaw;
            _pitch = _tPitch;
            _distance = _tDistance;
            _pivot = _tPivot;
        }

        private void Tick()
        {
            if (_rebuildQueued) Rebuild();

            double now = EditorApplication.timeSinceStartup;
            float dt = Mathf.Clamp((float)(now - _lastTime), 0f, 0.1f);
            _lastTime = now;

            if (Turntable && !_dragging) _tYaw += dt * 18f;
            AdvancePose(dt);

            float k = 1f - Mathf.Exp(-dt * 12f);
            bool moving = Mathf.Abs(Mathf.DeltaAngle(_yaw, _tYaw)) > 0.01f || Mathf.Abs(_pitch - _tPitch) > 0.01f
                          || Mathf.Abs(_distance - _tDistance) > 0.0005f || (_pivot - _tPivot).sqrMagnitude > 1e-7f;
            if (!moving) return;
            _yaw = Mathf.LerpAngle(_yaw, _tYaw, k);
            _pitch = Mathf.Lerp(_pitch, _tPitch, k);
            _distance = Mathf.Lerp(_distance, _tDistance, k);
            _pivot = Vector3.Lerp(_pivot, _tPivot, k);
            Repaint();
        }

        private Quaternion Rotation => Quaternion.Euler(_pitch, _yaw, 0f);

        private void PlaceCamera(Camera p_cam)
        {
            Quaternion rot = Rotation;
            p_cam.transform.SetPositionAndRotation(_pivot - rot * Vector3.forward * _distance, rot);
            p_cam.nearClipPlane = Mathf.Max(0.01f, _distance * 0.02f);
            if (_rim != null) _rim.transform.rotation = Quaternion.Euler(18f, _yaw + 160f, 0f); // stays behind the character
        }

        private void HandleInput(Rect p_rect)
        {
            Event e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown when p_rect.Contains(e.mousePosition) && GUIUtility.hotControl == 0:
                    if (e.clickCount == 2 && e.button == 0) { ResetView(); e.Use(); break; }
                    GUIUtility.hotControl = id;
                    _dragging = true;
                    e.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    bool pan = e.button == 2 || (e.button == 0 && e.alt) || (e.button == 1 && e.shift);
                    if (pan)
                    {
                        float scale = _distance * 2f * Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1f, p_rect.height);
                        Quaternion rot = Rotation;
                        _tPivot += (rot * Vector3.left * e.delta.x + rot * Vector3.up * e.delta.y) * scale;
                        _pivot = _tPivot;
                    }
                    else
                    {
                        _tYaw += e.delta.x * 0.45f;
                        _tPitch = Mathf.Clamp(_tPitch + e.delta.y * 0.35f, -40f, 85f);
                        _yaw = _tYaw;
                        _pitch = _tPitch;
                    }
                    Repaint();
                    e.Use();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    _dragging = false;
                    e.Use();
                    break;
                case EventType.ScrollWheel when p_rect.Contains(e.mousePosition):
                    float factor = Mathf.Pow(1.12f, e.delta.y > 0f ? 1f : -1f);
                    float newDistance = Mathf.Clamp(_tDistance * factor, MinDistance, MaxDistance);
                    // Zoom toward the point under the cursor (only when zooming in).
                    if (newDistance < _tDistance && _util != null)
                    {
                        Camera cam = _util.camera;
                        PlaceCamera(cam);
                        Vector2 uv = new((e.mousePosition.x - p_rect.x) / p_rect.width, 1f - (e.mousePosition.y - p_rect.y) / p_rect.height);
                        Ray ray = cam.ViewportPointToRay(new Vector3(uv.x, uv.y, 0f));
                        Vector3 target = ray.GetPoint(_tDistance);
                        _tPivot = Vector3.Lerp(_tPivot, target, 1f - newDistance / _tDistance);
                    }
                    _tDistance = newDistance;
                    Repaint();
                    e.Use();
                    break;
                case EventType.KeyDown when e.keyCode == KeyCode.F:
                    Focus(CharacterDesignerProfile.Active.focusPresets.FirstOrDefault()?.name);
                    e.Use();
                    break;
            }
        }

        // ------------------------------------------------------------------ drawing

        private void OnGUI()
        {
            Rect rect = _imgui.contentRect;
            if (rect.width < 4f || rect.height < 4f) return;

            if (_instance == null)
            {
                if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(rect, s_background);
                return;
            }
            if (!EnsureUtil()) return;

            // Repaint: handles are drawn into the preview texture with the preview camera. Other events: the same
            // handles run against the on-screen rect so they get the mouse. Handles go before the orbit control in
            // both, so control ids line up across event types and handles win the mouse.
            if (Event.current.type == EventType.Repaint)
            {
                _util.BeginPreview(rect, GUIStyle.none);
                RenderScene(rect.width / rect.height);
                InvokeHandles(null);
                _util.EndAndDrawPreview(rect);
                GUI.DrawTexture(rect, Vignette(), ScaleMode.StretchToFill, true);
            }
            else
            {
                Camera cam = _util.camera;
                cam.aspect = rect.width / rect.height;
                PlaceCamera(cam);
                InvokeHandles(rect);
            }

            HandleInput(rect);
        }

        private void InvokeHandles(Rect? p_screenRect)
        {
            if (DrawHandles == null) return;
            if (p_screenRect.HasValue) Handles.SetCamera(p_screenRect.Value, _util.camera);
            else Handles.SetCamera(_util.camera);
            try { DrawHandles.Invoke(this); }
            catch (Exception e) { Debug.LogException(e); }
        }

        private void RenderScene(float p_aspect)
        {
            Camera cam = _util.camera;
            cam.aspect = p_aspect;
            PlaceCamera(cam);
            DrawFloor();
            _util.Render(true);
        }

        private void DrawFloor()
        {
            if (_floorMesh == null) _floorMesh = BuildDisc(64);
            if (_floorMaterial == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Texture");
                if (shader == null) return;
                _floorMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                Texture2D tex = FloorTexture();
                _floorMaterial.mainTexture = tex;
                if (_floorMaterial.HasProperty("_BaseMap")) _floorMaterial.SetTexture("_BaseMap", tex);
            }
            float radius = Mathf.Max(0.8f, Mathf.Max(_bounds.extents.x, _bounds.extents.z) * 2.6f);
            var matrix = Matrix4x4.TRS(new Vector3(_bounds.center.x, _bounds.min.y - 0.002f, _bounds.center.z),
                                       Quaternion.identity, new Vector3(radius, 1f, radius));
            _util.DrawMesh(_floorMesh, matrix, _floorMaterial, 0);
        }

        private Texture2D _floorTexture;

        /// <summary>Soft contact shadow fading into the background colour at the edge.</summary>
        private Texture2D FloorTexture()
        {
            if (_floorTexture != null) return _floorTexture;
            const int size = 128;
            _floorTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            Color edge = s_background;
            Color plate = new(0.19f, 0.19f, 0.21f);
            Color shadow = new(0.07f, 0.07f, 0.08f);
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = new Vector2(x - size * 0.5f + 0.5f, y - size * 0.5f + 0.5f).magnitude / (size * 0.5f);
                Color c = Color.Lerp(plate, edge, Mathf.SmoothStep(0.35f, 1f, d));
                c = Color.Lerp(shadow, c, Mathf.SmoothStep(0.04f, 0.2f, d));
                pixels[y * size + x] = c;
            }
            _floorTexture.SetPixels(pixels);
            _floorTexture.Apply();
            return _floorTexture;
        }

        private static Mesh BuildDisc(int p_segments)
        {
            var verts = new Vector3[p_segments + 1];
            var uvs = new Vector2[p_segments + 1];
            var tris = new int[p_segments * 3];
            verts[0] = Vector3.zero;
            uvs[0] = new Vector2(0.5f, 0.5f);
            for (int i = 0; i < p_segments; i++)
            {
                float a = i / (float)p_segments * Mathf.PI * 2f;
                verts[i + 1] = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                uvs[i + 1] = new Vector2(Mathf.Cos(a) * 0.5f + 0.5f, Mathf.Sin(a) * 0.5f + 0.5f);
                tris[i * 3] = 0;
                tris[i * 3 + 1] = (i + 1) % p_segments + 1;
                tris[i * 3 + 2] = i + 1;
            }
            var mesh = new Mesh { name = "Character Designer Floor", hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private Texture2D Vignette()
        {
            if (_vignette != null) return _vignette;
            const int size = 64;
            _vignette = new Texture2D(size, size, TextureFormat.RGBA32, false)
                { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                Vector2 p = new((x + 0.5f) / size * 2f - 1f, (y + 0.5f) / size * 2f - 1f);
                float a = Mathf.SmoothStep(0.7f, 1.5f, p.magnitude) * 0.45f;
                pixels[y * size + x] = new Color(0.02f, 0.02f, 0.03f, a);
            }
            _vignette.SetPixels(pixels);
            _vignette.Apply();
            return _vignette;
        }
    }
}
