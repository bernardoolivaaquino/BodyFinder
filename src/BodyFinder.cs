// BodyFinder - Tracking Station celestial body search & system tree for KSP 1.12.x
// Written for C# 5 (compiles with the .NET Framework csc.exe).

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using KSP.UI.Screens;
using UnityEngine;

[assembly: System.Reflection.AssemblyTitle("BodyFinder")]
[assembly: System.Reflection.AssemblyVersion("1.0.3.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.0.3.0")]
[assembly: KSPAssembly("BodyFinder", 1, 0, 3)]

namespace BodyFinder
{
    [KSPAddon(KSPAddon.Startup.TrackingStation, false)]
    public class BodyFinder : MonoBehaviour
    {
        private const int WindowId = 0x5B0DF1;
        private const string SearchControlName = "BodyFinder_Search";
        private const string MouseLockId = "BodyFinder_MouseLock";
        private const string KeyLockId = "BodyFinder_KeyLock";

        // settings
        private Rect windowRect = new Rect(-1, 120, DefaultWidth, DefaultHeight);
        private bool visible = true;
        private bool zoomOnSelect = true;
        private bool groupSystems = true;
        private HashSet<string> expanded = new HashSet<string>();

        // state
        private string search = "";
        private Vector2 scroll;
        private bool uiHidden;
        private bool resizing;
        private int resizeButton;
        private Vector2 resizeGrab;
        private const float DefaultWidth = 340f, DefaultHeight = 560f;
        private const float MinWidth = 280f, MinHeight = 320f;
        private bool mouseLocked;
        private bool keyLocked;
        private bool focusSearchNextFrame;
        private ApplicationLauncherButton appButton;
        private Texture2D icon;

        private List<CelestialBody> roots = new List<CelestialBody>();
        private Dictionary<CelestialBody, List<CelestialBody>> children = new Dictionary<CelestialBody, List<CelestialBody>>();
        private Dictionary<CelestialBody, string> names = new Dictionary<CelestialBody, string>();
        private Dictionary<CelestialBody, int> depth = new Dictionary<CelestialBody, int>();

        // the real orbital hierarchy, as the planet packs define it
        private List<CelestialBody> rawRoots = new List<CelestialBody>();
        private Dictionary<CelestialBody, List<CelestialBody>> rawChildren = new Dictionary<CelestialBody, List<CelestialBody>>();
        private HashSet<CelestialBody> stars = new HashSet<CelestialBody>();
        private HashSet<CelestialBody> barycenters = new HashSet<CelestialBody>();
        // bodies pulled up to the top level -> the body they really orbit
        private Dictionary<CelestialBody, CelestialBody> movedFrom = new Dictionary<CelestialBody, CelestialBody>();

        private GUIStyle rowStyle, rowSelectedStyle, starStyle, baryStyle, foldStyle, countStyle, pathStyle, headerStyle;
        private bool stylesReady;

        // ------------------------------------------------------------------ lifecycle

        public void Start()
        {
            LoadSettings();
            BuildTree();
            icon = MakeIcon();

            GameEvents.onGUIApplicationLauncherReady.Add(OnAppLauncherReady);
            GameEvents.onGUIApplicationLauncherUnreadifying.Add(OnAppLauncherUnreadifying);
            GameEvents.onHideUI.Add(OnHideUI);
            GameEvents.onShowUI.Add(OnShowUI);
            if (ApplicationLauncher.Ready) OnAppLauncherReady();
        }

        public void OnDestroy()
        {
            GameEvents.onGUIApplicationLauncherReady.Remove(OnAppLauncherReady);
            GameEvents.onGUIApplicationLauncherUnreadifying.Remove(OnAppLauncherUnreadifying);
            GameEvents.onHideUI.Remove(OnHideUI);
            GameEvents.onShowUI.Remove(OnShowUI);
            RemoveAppButton();
            SetMouseLock(false);
            SetKeyLock(false);
            SaveSettings();
        }

        private void OnHideUI() { uiHidden = true; }
        private void OnShowUI() { uiHidden = false; }

        private void OnAppLauncherReady()
        {
            if (appButton != null || ApplicationLauncher.Instance == null) return;
            appButton = ApplicationLauncher.Instance.AddModApplication(
                OnButtonOn, OnButtonOff, null, null, null, null,
                ApplicationLauncher.AppScenes.TRACKSTATION, icon);
            if (visible) appButton.SetTrue(false); else appButton.SetFalse(false);
        }

        private void OnAppLauncherUnreadifying(GameScenes scene) { RemoveAppButton(); }

        private void RemoveAppButton()
        {
            if (appButton != null && ApplicationLauncher.Instance != null)
                ApplicationLauncher.Instance.RemoveModApplication(appButton);
            appButton = null;
        }

        private void OnButtonOn() { visible = true; focusSearchNextFrame = true; }
        private void OnButtonOff() { visible = false; }

        private void SetVisible(bool v)
        {
            visible = v;
            if (appButton != null) { if (v) appButton.SetTrue(false); else appButton.SetFalse(false); }
            if (v) focusSearchNextFrame = true;
        }

        // ------------------------------------------------------------------ data

        private void BuildTree()
        {
            roots.Clear(); children.Clear(); names.Clear(); depth.Clear();
            rawRoots.Clear(); rawChildren.Clear(); movedFrom.Clear();
            List<CelestialBody> bodies = FlightGlobals.Bodies;
            if (bodies == null) return;

            // 1. the real hierarchy from the config files
            foreach (CelestialBody b in bodies)
            {
                if (b == null) continue;
                names[b] = GetName(b);
                rawChildren[b] = new List<CelestialBody>();
            }
            foreach (CelestialBody b in bodies)
            {
                if (b == null) continue;
                CelestialBody parent = RealParent(b);
                if (parent == null || !rawChildren.ContainsKey(parent)) rawRoots.Add(b);
                else rawChildren[parent].Add(b);
            }
            foreach (List<CelestialBody> list in rawChildren.Values) list.Sort(CompareByOrbit);
            rawRoots.Sort(delegate(CelestialBody a, CelestialBody c)
            {
                int s = c.isStar.CompareTo(a.isStar);
                return s != 0 ? s : CompareByOrbit(a, c);
            });

            DetectStarsAndBarycenters(bodies);

            // 2. the tree we display
            foreach (KeyValuePair<CelestialBody, List<CelestialBody>> kv in rawChildren)
                children[kv.Key] = new List<CelestialBody>(kv.Value);

            if (groupSystems)
            {
                // walk the real tree in order and pull every star system up to the top level
                foreach (CelestialBody r in rawRoots) CollectSystems(r, null, 0);
            }
            else
            {
                roots.AddRange(rawRoots);
            }

            foreach (CelestialBody r in roots) SetDepth(r, 0, 0);

            // first time: expand the top-level stars so planets are visible
            if (expanded.Count == 0)
                foreach (CelestialBody r in roots) expanded.Add(r.bodyName);
        }

        private static CelestialBody RealParent(CelestialBody b)
        {
            CelestialBody p = null;
            try { p = b.referenceBody; } catch { }
            return (p == b) ? null : p;
        }

        private void CollectSystems(CelestialBody b, CelestialBody parent, int guard)
        {
            if (guard > 64) return;
            if (parent == null)
            {
                roots.Add(b);
            }
            else if (ShouldPromote(b, parent))
            {
                roots.Add(b);
                children[parent].Remove(b);
                movedFrom[b] = parent;
            }
            foreach (CelestialBody c in rawChildren[b]) CollectSystems(c, b, guard + 1);
        }

        // Stars get their own top-level entry, and so do barycenters that hold stars
        // (binary/triple star systems). Stars inside such a barycenter stay grouped in it.
        // Barycenters of double planets stay where they are, next to the other planets.
        private bool ShouldPromote(CelestialBody b, CelestialBody parent)
        {
            if (IsStarSystemBarycenter(b)) return true;
            if (stars.Contains(b)) return !IsStarSystemBarycenter(parent);
            return false;
        }

        private bool IsStarSystemBarycenter(CelestialBody b)
        {
            if (b == null || !barycenters.Contains(b)) return false;
            foreach (CelestialBody c in rawChildren[b]) if (stars.Contains(c)) return true;
            return false;
        }

        private void DetectStarsAndBarycenters(List<CelestialBody> bodies)
        {
            stars.Clear(); barycenters.Clear();

            // Kopernicus creates a KopernicusStar (a subclass of the stock Sun) for every star
            try
            {
                foreach (Sun s in FindObjectsOfType<Sun>())
                    if (s != null && s.sun != null) stars.Add(s.sun);
            }
            catch { }

            foreach (CelestialBody b in bodies)
            {
                if (b == null) continue;
                if (b.isStar || HasStarComponent(b)) { stars.Add(b); continue; }
                if (LooksLikeBarycenter(b)) barycenters.Add(b);
            }
        }

        private static bool HasStarComponent(CelestialBody b)
        {
            if (b.scaledBody == null) return false;
            try
            {
                foreach (Component c in b.scaledBody.GetComponents<Component>())
                {
                    if (c == null) continue;
                    string n = c.GetType().Name;
                    if (n == "KopernicusStar" || n == "ScaledSun" || n == "StarComponent") return true;
                }
            }
            catch { }
            return false;
        }

        private bool LooksLikeBarycenter(CelestialBody b)
        {
            string n = (b.bodyName ?? "") + " " + NameOf(b);
            if (n.IndexOf("barycent", StringComparison.OrdinalIgnoreCase) >= 0) return true;

            // Kopernicus barycenters are invisible bodies with no terrain that hold other bodies
            if (rawChildren[b].Count < 2 || b.pqsController != null || b.scaledBody == null) return false;
            Renderer r = b.scaledBody.GetComponent<Renderer>();
            return r == null || !r.enabled;
        }

        private void SetDepth(CelestialBody b, int d, int guard)
        {
            if (guard > 64) return;
            depth[b] = d;
            foreach (CelestialBody c in children[b]) SetDepth(c, d + 1, guard + 1);
        }

        private static int CompareByOrbit(CelestialBody a, CelestialBody b)
        {
            double sa = (a.orbit != null) ? a.orbit.semiMajorAxis : 0;
            double sb = (b.orbit != null) ? b.orbit.semiMajorAxis : 0;
            int c = sa.CompareTo(sb);
            return c != 0 ? c : string.Compare(a.bodyName, b.bodyName, StringComparison.OrdinalIgnoreCase);
        }

        private static string GetName(CelestialBody b)
        {
            try
            {
                string n = b.displayName.LocalizeRemoveGender();
                if (!string.IsNullOrEmpty(n)) return n;
            }
            catch { }
            return b.bodyName;
        }

        private string NameOf(CelestialBody b)
        {
            string n;
            return names.TryGetValue(b, out n) ? n : b.bodyName;
        }

        private string PathOf(CelestialBody b)
        {
            List<string> parts = new List<string>();
            CelestialBody p = null;
            try { p = b.referenceBody; } catch { }
            int guard = 0;
            while (p != null && p != b && guard++ < 32)
            {
                parts.Insert(0, NameOf(p));
                CelestialBody next = null;
                try { next = p.referenceBody; } catch { }
                if (next == p) break;
                p = next;
            }
            return string.Join(" > ", parts.ToArray());
        }

        private string KindOf(CelestialBody b)
        {
            if (stars.Contains(b)) return "Star";
            if (barycenters.Contains(b)) return "Barycenter";
            // look past barycenters: the two halves of a double planet are planets, not moons
            CelestialBody p = RealParent(b);
            int guard = 0;
            while (p != null && barycenters.Contains(p) && guard++ < 16) p = RealParent(p);
            if (p == null || stars.Contains(p)) return "Planet";
            return "Moon";
        }

        // ------------------------------------------------------------------ actions

        private void FocusBody(CelestialBody b)
        {
            PlanetariumCamera cam = PlanetariumCamera.fetch;
            if (cam == null || b == null) return;
            if (b.MapObject == null)
            {
                ScreenMessages.PostScreenMessage("BodyFinder: " + NameOf(b) + " has no map object and can't be focused.", 4f, ScreenMessageStyle.UPPER_CENTER);
                return;
            }
            if (!cam.targets.Contains(b.MapObject)) cam.AddTarget(b.MapObject);
            cam.SetTarget(b.MapObject);

            if (zoomOnSelect) StartCoroutine(ZoomTo(b));
        }

        private IEnumerator ZoomTo(CelestialBody b)
        {
            yield return null;
            PlanetariumCamera cam = PlanetariumCamera.fetch;
            if (cam == null || cam.target != b.MapObject) yield break;
            float scaledRadius = (float)(b.Radius * ScaledSpace.InverseScaleFactor);
            float dist = Mathf.Clamp(scaledRadius * 6f, cam.minDistance, cam.maxDistance);
            cam.SetDistance(dist);
        }

        private CelestialBody CurrentTarget()
        {
            PlanetariumCamera cam = PlanetariumCamera.fetch;
            if (cam == null || cam.target == null) return null;
            return cam.target.celestialBody;
        }

        private void ExpandPathTo(CelestialBody b)
        {
            CelestialBody p = null;
            try { p = b.referenceBody; } catch { }
            int guard = 0;
            while (p != null && p != b && guard++ < 32)
            {
                expanded.Add(p.bodyName);
                CelestialBody next = null;
                try { next = p.referenceBody; } catch { }
                if (next == p) break;
                p = next;
            }
        }

        // ------------------------------------------------------------------ input locks

        public void Update()
        {
            bool show = visible && !uiHidden;
            if (!show) resizing = false;
            UpdateResize();
            bool over = show && (windowRect.Contains(GuiMouse()) || resizing);
            SetMouseLock(over);
            if (!show) SetKeyLock(false);
        }

        private void SetMouseLock(bool on)
        {
            if (on == mouseLocked) return;
            mouseLocked = on;
            if (on)
                InputLockManager.SetControlLock(ControlTypes.CAMERACONTROLS | ControlTypes.MAP_UI | ControlTypes.TRACKINGSTATION_UI | ControlTypes.MAP, MouseLockId);
            else
                InputLockManager.RemoveControlLock(MouseLockId);
        }

        private void SetKeyLock(bool on)
        {
            if (on == keyLocked) return;
            keyLocked = on;
            if (on)
                InputLockManager.SetControlLock(ControlTypes.KEYBOARDINPUT | ControlTypes.TIMEWARP | ControlTypes.CAMERACONTROLS | ControlTypes.MAP, KeyLockId);
            else
                InputLockManager.RemoveControlLock(KeyLockId);
        }

        private static float UiScale()
        {
            float s = GameSettings.UI_SCALE;
            return (s <= 0.1f) ? 1f : s;
        }

        // ------------------------------------------------------------------ GUI

        public void OnGUI()
        {
            if (!visible || uiHidden) return;

            GUI.skin = HighLogic.Skin;
            InitStyles();

            float s = UiScale();
            Matrix4x4 old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));

            if (windowRect.x < 0) windowRect.x = Screen.width / s - windowRect.width - 20f;
            windowRect = GUILayout.Window(WindowId, windowRect, DrawWindow, "Body Finder");
            ClampWindow(s);

            GUI.matrix = old;
        }

        private void ClampWindow(float s)
        {
            float w = Screen.width / s, h = Screen.height / s;
            windowRect.width = Mathf.Clamp(windowRect.width, MinWidth, w);
            windowRect.height = Mathf.Clamp(windowRect.height, MinHeight, h);
            windowRect.x = Mathf.Clamp(windowRect.x, 0f, w - 60f);
            windowRect.y = Mathf.Clamp(windowRect.y, 0f, h - 40f);
        }

        private void InitStyles()
        {
            if (stylesReady) return;
            stylesReady = true;

            rowStyle = new GUIStyle(GUI.skin.button);
            rowStyle.alignment = TextAnchor.MiddleLeft;
            rowStyle.padding = new RectOffset(6, 4, 2, 2);
            rowStyle.margin = new RectOffset(0, 0, 1, 1);
            rowStyle.fixedHeight = 22f;

            rowSelectedStyle = new GUIStyle(rowStyle);
            rowSelectedStyle.normal.textColor = new Color(0.45f, 1f, 0.45f);
            rowSelectedStyle.hover.textColor = new Color(0.6f, 1f, 0.6f);
            rowSelectedStyle.fontStyle = FontStyle.Bold;

            starStyle = new GUIStyle(rowStyle);
            starStyle.normal.textColor = new Color(1f, 0.85f, 0.35f);
            starStyle.hover.textColor = new Color(1f, 0.92f, 0.6f);

            baryStyle = new GUIStyle(rowStyle);
            baryStyle.normal.textColor = new Color(0.55f, 0.8f, 1f);
            baryStyle.hover.textColor = new Color(0.7f, 0.88f, 1f);
            baryStyle.fontStyle = FontStyle.Italic;

            foldStyle = new GUIStyle(GUI.skin.button);
            foldStyle.padding = new RectOffset(0, 0, 0, 0);
            foldStyle.margin = new RectOffset(0, 2, 1, 1);
            foldStyle.fixedWidth = 22f;
            foldStyle.fixedHeight = 22f;
            foldStyle.alignment = TextAnchor.MiddleCenter;
            foldStyle.fontStyle = FontStyle.Bold;

            countStyle = new GUIStyle(GUI.skin.label);
            countStyle.normal.textColor = new Color(0.65f, 0.65f, 0.65f);
            countStyle.alignment = TextAnchor.MiddleRight;
            countStyle.fixedHeight = 22f;
            countStyle.margin = new RectOffset(2, 4, 1, 1);
            countStyle.fontSize = Math.Max(10, GUI.skin.label.fontSize - 1);

            pathStyle = new GUIStyle(GUI.skin.label);
            pathStyle.normal.textColor = new Color(0.6f, 0.6f, 0.6f);
            pathStyle.fontSize = Math.Max(10, GUI.skin.label.fontSize - 2);
            pathStyle.margin = new RectOffset(8, 4, 0, 4);
            pathStyle.padding = new RectOffset(0, 0, 0, 0);
            pathStyle.wordWrap = false;

            headerStyle = new GUIStyle(GUI.skin.label);
            headerStyle.normal.textColor = new Color(0.7f, 0.7f, 0.7f);
        }

        private void DrawWindow(int id)
        {
            Event e = Event.current;

            // keyboard handling for the search box
            bool searchFocused = GUI.GetNameOfFocusedControl() == SearchControlName;
            if (searchFocused && e.type == EventType.KeyDown)
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                {
                    CelestialBody first = Matches().FirstOrDefault();
                    if (first != null) { FocusBody(first); ExpandPathTo(first); }
                    e.Use();
                }
                else if (e.keyCode == KeyCode.Escape)
                {
                    if (search.Length > 0) search = "";
                    else GUIUtility.keyboardControl = 0;
                    e.Use();
                }
            }

            GUILayout.BeginHorizontal();
            GUILayout.Label("Search:", GUILayout.ExpandWidth(false));
            GUI.SetNextControlName(SearchControlName);
            search = GUILayout.TextField(search ?? "", GUILayout.ExpandWidth(true));
            if (GUILayout.Button("X", GUILayout.Width(24f))) { search = ""; GUIUtility.keyboardControl = 0; }
            GUILayout.EndHorizontal();

            if (focusSearchNextFrame && e.type == EventType.Repaint)
            {
                GUI.FocusControl(SearchControlName);
                focusSearchNextFrame = false;
            }
            SetKeyLock(GUI.GetNameOfFocusedControl() == SearchControlName);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Expand all")) foreach (CelestialBody b in children.Keys) if (children[b].Count > 0) expanded.Add(b.bodyName);
            if (GUILayout.Button("Collapse all")) expanded.Clear();
            if (GUILayout.Button("Refresh", GUILayout.ExpandWidth(false))) BuildTree();
            GUILayout.EndHorizontal();

            zoomOnSelect = GUILayout.Toggle(zoomOnSelect, " Zoom in on selected body");
            bool group = GUILayout.Toggle(groupSystems, " Show each star system separately");
            if (group != groupSystems) { groupSystems = group; BuildTree(); }

            CelestialBody current = CurrentTarget();

            scroll = GUILayout.BeginScrollView(scroll, false, true, GUILayout.ExpandHeight(true));
            if (string.IsNullOrEmpty(search.Trim()))
            {
                for (int i = 0; i < roots.Count; i++)
                {
                    if (i > 0 && groupSystems) GUILayout.Space(4f);
                    DrawNode(roots[i], current, 0);
                }
            }
            else
            {
                List<CelestialBody> results = Matches().ToList();
                GUILayout.Label(results.Count + (results.Count == 1 ? " match" : " matches") + "  (Enter = go to first)", headerStyle);
                foreach (CelestialBody b in results) DrawResult(b, current);
            }
            GUILayout.EndScrollView();

            GUILayout.BeginHorizontal();
            GUILayout.Label(FlightGlobals.Bodies.Count + " bodies", headerStyle);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Close", GUILayout.ExpandWidth(false))) SetVisible(false);
            GUILayout.Space(30f); // keep clear of the // resize corner
            GUILayout.EndHorizontal();

            DrawResizeHandle();
            GUI.DragWindow(new Rect(0, 0, 10000, 24));
        }

        private IEnumerable<CelestialBody> Matches()
        {
            string q = (search ?? "").Trim();
            if (q.Length == 0) return Enumerable.Empty<CelestialBody>();
            return names.Keys
                .Where(b => NameOf(b).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                         || b.bodyName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(b => NameOf(b).StartsWith(q, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ThenBy(b => NameOf(b), StringComparer.OrdinalIgnoreCase);
        }

        private void DrawNode(CelestialBody b, CelestialBody current, int guard)
        {
            if (guard > 64) return;
            List<CelestialBody> kids = children[b];
            bool isOpen = expanded.Contains(b.bodyName);
            int d = depth.ContainsKey(b) ? depth[b] : 0;

            GUILayout.BeginHorizontal();
            GUILayout.Space(d * 16f);
            if (kids.Count > 0)
            {
                if (GUILayout.Button(isOpen ? "-" : "+", foldStyle))
                {
                    if (isOpen) expanded.Remove(b.bodyName); else expanded.Add(b.bodyName);
                    isOpen = !isOpen;
                }
            }
            else
            {
                GUILayout.Space(24f);
            }

            if (GUILayout.Button(new GUIContent(NameOf(b), KindOf(b)), StyleFor(b, current), GUILayout.ExpandWidth(true)))
                FocusBody(b);

            if (kids.Count > 0)
                GUILayout.Label(CountLabel(b, kids), countStyle, GUILayout.ExpandWidth(false));
            GUILayout.EndHorizontal();

            // a star system that was pulled up to the top: say what it really orbits
            CelestialBody realParent;
            if (movedFrom.TryGetValue(b, out realParent))
            {
                GUILayout.BeginHorizontal();
                GUILayout.Space(d * 16f + 24f);
                GUILayout.Label(KindOf(b) + ", orbits " + NameOf(realParent), pathStyle);
                GUILayout.EndHorizontal();
            }

            if (isOpen)
                foreach (CelestialBody c in kids) DrawNode(c, current, guard + 1);
        }

        private GUIStyle StyleFor(CelestialBody b, CelestialBody current)
        {
            if (b == current) return rowSelectedStyle;
            if (stars.Contains(b)) return starStyle;
            if (barycenters.Contains(b)) return baryStyle;
            return rowStyle;
        }

        private string CountLabel(CelestialBody b, List<CelestialBody> kids)
        {
            int n = kids.Count;
            bool anyStar = false, anyBary = false;
            foreach (CelestialBody k in kids)
            {
                if (stars.Contains(k)) anyStar = true;
                else if (barycenters.Contains(k)) anyBary = true;
            }
            if (anyStar && kids.All(k => stars.Contains(k))) return n + (n == 1 ? " star" : " stars");
            if (anyStar || anyBary) return n + (n == 1 ? " body" : " bodies");
            if (stars.Contains(b)) return n + (n == 1 ? " planet" : " planets");
            if (barycenters.Contains(b)) return n + (n == 1 ? " body" : " bodies");
            return n + (n == 1 ? " moon" : " moons");
        }

        private void DrawResult(CelestialBody b, CelestialBody current)
        {
            if (GUILayout.Button(NameOf(b) + "   [" + KindOf(b) + "]", StyleFor(b, current), GUILayout.ExpandWidth(true)))
            {
                FocusBody(b);
                ExpandPathTo(b);
            }
            string path = PathOf(b);
            if (path.Length > 0) GUILayout.Label("in " + path, pathStyle);
        }

        private void DrawResizeHandle()
        {
            Rect handle = new Rect(windowRect.width - 26f, windowRect.height - 26f, 24f, 24f);
            GUI.Box(handle, "//");
            Event e = Event.current;
            if (e.type == EventType.MouseDown && (e.button == 0 || e.button == 1) && handle.Contains(e.mousePosition))
            {
                if (e.clickCount >= 2)
                {
                    // double-click the corner: back to the default size
                    resizing = false;
                    windowRect.width = DefaultWidth;
                    windowRect.height = DefaultHeight;
                }
                else
                {
                    resizing = true;
                    resizeButton = e.button;
                    // remember where inside the corner we grabbed, so the window doesn't jump
                    resizeGrab = new Vector2(windowRect.width - e.mousePosition.x, windowRect.height - e.mousePosition.y);
                }
                e.Use();
            }
        }

        // Resizing follows the real mouse every frame, so it keeps working when the
        // cursor leaves the window and always stops when the button is released.
        private void UpdateResize()
        {
            if (!resizing) return;
            if (!Input.GetMouseButton(resizeButton)) { resizing = false; return; }
            Vector2 m = GuiMouse();
            windowRect.width = Mathf.Max(MinWidth, m.x - windowRect.x + resizeGrab.x);
            windowRect.height = Mathf.Max(MinHeight, m.y - windowRect.y + resizeGrab.y);
        }

        private static Vector2 GuiMouse()
        {
            return new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y) / UiScale();
        }

        // ------------------------------------------------------------------ icon

        private static Texture2D MakeIcon()
        {
            const int size = 38;
            Texture2D t = new Texture2D(size, size, TextureFormat.ARGB32, false);
            Color clear = new Color(0, 0, 0, 0);
            Color white = Color.white;
            float cx = 15f, cy = 23f, rOuter = 10f, rInner = 7f; // y grows upward in textures
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = x + 0.5f, py = y + 0.5f;
                    float dist = Mathf.Sqrt((px - cx) * (px - cx) + (py - cy) * (py - cy));
                    float a = 0f;
                    // lens ring with soft edges
                    a = Mathf.Max(a, Mathf.Clamp01(rOuter + 0.5f - dist) * Mathf.Clamp01(dist - rInner + 0.5f));
                    // handle: thick segment from ring edge toward bottom-right
                    Vector2 p0 = new Vector2(cx + 7.5f, cy - 7.5f), p1 = new Vector2(31f, 7f);
                    float hd = DistToSegment(new Vector2(px, py), p0, p1);
                    a = Mathf.Max(a, Mathf.Clamp01(3.2f - hd));
                    t.SetPixel(x, y, a > 0f ? new Color(white.r, white.g, white.b, a) : clear);
                }
            }
            t.Apply();
            return t;
        }

        private static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float tt = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * tt);
        }

        // ------------------------------------------------------------------ settings

        private void LoadSettings()
        {
            try
            {
                KSP.IO.PluginConfiguration cfg = KSP.IO.PluginConfiguration.CreateForType<BodyFinder>();
                cfg.load();
                windowRect.x = (float)cfg.GetValue<double>("x", -1);
                windowRect.y = (float)cfg.GetValue<double>("y", 120);
                windowRect.width = (float)cfg.GetValue<double>("w", DefaultWidth);
                windowRect.height = (float)cfg.GetValue<double>("h", DefaultHeight);
                visible = cfg.GetValue<bool>("visible", true);
                zoomOnSelect = cfg.GetValue<bool>("zoom", true);
                groupSystems = cfg.GetValue<bool>("groupSystems", true);
                string ex = cfg.GetValue<string>("expanded", "");
                expanded = new HashSet<string>(ex.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries));
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[BodyFinder] Could not load settings: " + ex.Message);
            }
        }

        private void SaveSettings()
        {
            try
            {
                KSP.IO.PluginConfiguration cfg = KSP.IO.PluginConfiguration.CreateForType<BodyFinder>();
                cfg.SetValue("x", (double)windowRect.x);
                cfg.SetValue("y", (double)windowRect.y);
                cfg.SetValue("w", (double)windowRect.width);
                cfg.SetValue("h", (double)windowRect.height);
                cfg.SetValue("visible", visible);
                cfg.SetValue("zoom", zoomOnSelect);
                cfg.SetValue("groupSystems", groupSystems);
                cfg.SetValue("expanded", string.Join("|", expanded.ToArray()));
                cfg.save();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[BodyFinder] Could not save settings: " + ex.Message);
            }
        }
    }
}
