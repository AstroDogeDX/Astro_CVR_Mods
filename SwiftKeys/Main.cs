using System.Reflection;
using ABI_RC.Core;
using ABI_RC.Core.InteractionSystem;
using ABI_RC.Core.Player;
using ABI_RC.Core.Savior;
using ABI_RC.Core.UI;
using ABI_RC.Core.UI.UIRework;
using ABI_RC.Core.UI.UIRework.Managers;
using ABI_RC.Systems.InputManagement;
using ABI_RC.Systems.InputManagement.InputModules;
using Astro.SwiftKeys;
using HarmonyLib;
using MelonLoader;
using UnityEngine;
using UnityEngine.InputSystem;

[assembly: AssemblyVersion("0.17.0")]
[assembly: AssemblyMetadata("HotReload", "true")]
[assembly: MelonInfo(typeof(SwiftKeysMod), "SwiftKeys", "0.17.0", "AstroDoge")]
[assembly: MelonGame("", "ChilloutVR")]
[assembly: MelonPlatform(MelonPlatformAttribute.CompatiblePlatforms.WINDOWS_X64)]
[assembly: MelonPlatformDomain(MelonPlatformDomainAttribute.CompatibleDomains.MONO)]
[assembly: HarmonyDontPatchAll]

namespace Astro.SwiftKeys;

public sealed class SwiftKeysMod : MelonMod
{
    private static SwiftKeysMod mod;
    private static KeyboardManager owner;
    private static MeshRenderer hiddenStock;
    private static Panel panel;
    private static Editor edit;
    private static object[] request;
    private static bool stock, shift, caps;
    private static int escapeFrame = -1;
    private static Task<Predictor> loading;
    private static Predictor predictor;
    private static MethodInfo show, submit, close, notify;
    private static ControllerRay ray;
    private static readonly KeyPointer left = new(), right = new(), desktop = new();
    private static readonly KeyPointer[] pointers = { left, right, desktop };
    private static KeyPointer Current => !ray || ray.isDesktopRay || ray.isHeadRay
        ? desktop : ray.hand == CVRHand.Left ? left : right;

    private static MelonPreferences_Entry<bool> enabled, swipe, autoCapitalize, toolkit;
    private static MelonPreferences_Entry<float> size, horizontal, vertical;
    private static SavedPlacement vrPosition;
    private static bool Desktop => !MetaPort.Instance || !MetaPort.Instance.isUsingVr;

    private sealed class SavedPlacement
    {
        internal readonly MelonPreferences_Entry<float> X, Y, Depth;

        internal SavedPlacement(MelonPreferences_Category category, string prefix)
        {
            X = category.CreateEntry(prefix+"OffsetX",0f,is_hidden:true);
            Y = category.CreateEntry(prefix+"OffsetY",0f,is_hidden:true);
            Depth = category.CreateEntry(prefix+"Depth",1f,is_hidden:true);
        }
    }
    private static MenuOffsets desktopMenu, vrMenu;

    private sealed class MenuOffsets
    {
        private readonly MelonPreferences_Entry<float> x, y, z;

        internal MenuOffsets(MelonPreferences_Category category, string mode)
        {
            string prefix = mode + "MenuOffset";
            string label = mode == "Desktop" ? "Desktop full keyboard" : "VR main menu";
            x = category.CreateEntry(prefix+"X",0f,$"{label} X (+right)",
                "Move the keyboard along the menu's horizontal axis. Negative moves left.");
            y = category.CreateEntry(prefix+"Y",0f,$"{label} Y (+up)",
                "Move the keyboard along the menu's vertical axis. Try -0.1 to lower it.");
            z = category.CreateEntry(prefix+"Z",0f,$"{label} Z (+farther away)",
                "Adjust the keyboard distance. Negative brings it closer.");
        }

        internal Vector3 Value => new(x.Value,y.Value,z.Value);
    }

    internal static Vector3 MenuOffset(bool vr) => (vr ? vrMenu : desktopMenu).Value;

    private static bool mainMenu;
    private static bool comms;
    private static readonly CommsHistory history = new();
    private static MelonPreferences_Entry<bool> persistentComms, autoCorrect, alwaysFullDesktop;
    private static Panel closingPanel;
    private static bool expanded, lastDefault;
    private static PanelMode Mode => !Desktop ? PanelMode.VR : expanded ? PanelMode.Expanded : PanelMode.Compact;
    private static readonly Placement placement = new();
    private static bool toolkitFailed;
    private MelonPreferences_Category prefs;
    private PreferenceMenus menus;

    public override void OnInitializeMelon()
    {
        mod = this;
        prefs = MelonPreferences.CreateCategory("SwiftKeys");
        enabled = prefs.CreateEntry("Enabled", true);
        autoCapitalize = prefs.CreateEntry("AutoCapitalize",true,"Capitalize sentences automatically");
        autoCorrect = prefs.CreateEntry("AutoCorrect",false,"Automatically fix common typos",
            "Apply known typing mistakes at a word boundary. Other spelling guesses always require a tap.");
        persistentComms = prefs.CreateEntry("PersistentComms",true,"Keep Text Comms open after sending");
        alwaysFullDesktop = prefs.CreateEntry("AlwaysFullDesktop",false,"Always open the full keyboard on desktop",
            "Start each desktop input expanded. Use Collapse or Expand to switch for the current draft.");
        var oldWide = prefs.CreateEntry("Wide",true,is_hidden:true);
        horizontal = prefs.CreateEntry("Horizontal",oldWide.Value ? 1f : 1f/Layout.Wide,"Width multiplier");
        vertical = prefs.CreateEntry("Vertical",1f,"Height multiplier");
        // Remember manual placement for Comms without exposing a second set of offsets.
        vrPosition = new SavedPlacement(prefs,"");
        toolkit = prefs.CreateEntry("UseToolkit",true,"Render with UI Toolkit");
        swipe = prefs.CreateEntry("Swipe", true, "Experimental swipe typing");
        size = prefs.CreateEntry("Size",1f,"Keyboard size (0.5 to 2)");
        desktopMenu = new MenuOffsets(prefs,"Desktop");
        vrMenu = new MenuOffsets(prefs,"VR");
        SavePreferences();
        LoggerInstance.Msg($"Registered {prefs.Entries.Count} SwiftKeys preferences.");
        menus = new PreferenceMenus(prefs,LoggerInstance);
        try
        {
            var manager = typeof(KeyboardManager);
            var input = typeof(CVRUIManagerBaseInput);
            MethodInfo Find(Type type, string name) => AccessTools.Method(type, name)
                ?? throw new MissingMethodException(type.Name, name);
            void Patch(Type type, string name, string prefix, string postfix = null) =>
                HarmonyInstance.Patch(Find(type,name),
                    prefix == null ? null : new HarmonyMethod(typeof(SwiftKeysMod),prefix),
                    postfix == null ? null : new HarmonyMethod(typeof(SwiftKeysMod),postfix));
            submit = Find(manager,"OnKeyboardSubmit");
            close = Find(manager,"OnKeyboardClose");
            notify = Find(manager,"OnKeyboardTextInputTrigger");
            show = Find(manager,"ShowKeyboard");
            if (show.GetParameters().Length != 9) throw new MissingMethodException("Unexpected keyboard signature");
            Patch(typeof(ControllerRay),"HandleMenuUIInteraction",nameof(BeginRay),nameof(EndRay));
            Patch(typeof(ControllerRay),"HandleMenuUIInteractionRelease",nameof(BeginRelease),nameof(EndRelease));
            Patch(typeof(ControllerRay),"UpdateLineRendererAlpha",nameof(BeginLine),nameof(EndLine));
            Patch(typeof(CohtmlViewInputHandler),"RaycastCohtmlPlane",null,nameof(CheckBounds));
            Patch(typeof(CohtmlViewInputHandler),"RayToView",nameof(KeyboardFirst));
            Patch(typeof(CohtmlViewInputHandler),"InputToView",nameof(Pointer));
            Patch(input,"OnCharEvent",nameof(Typed));
            Patch(input,"OnKeyEvent",nameof(AllowStock));
            Patch(input,"OnTouchEvent",nameof(AllowStock));
            Patch(input,"ToggleView",nameof(Toggle));
            var buttons = AccessTools.Method(typeof(CVRInputModule),"Update_Always",
                new[] { typeof(bool),typeof(bool),typeof(bool),typeof(bool) });
            if (buttons != null)
                HarmonyInstance.Patch(buttons,prefix:new HarmonyMethod(typeof(SwiftKeysMod),nameof(GuardEscape)));
            else LoggerInstance.Warning("CVR menu input hook unavailable. Escape may also toggle the main menu.");
            Patch(manager,"ShowKeyboard",null,nameof(Open));
            loading = Task.Run(() => new Predictor());
            LoggerInstance.Msg($"Keyboard hooks ready. UI Toolkit shader available: {Shader.Find("Hidden/Internal-UIRDefault") != null}.");
        }
        catch (Exception error)
        {
            HarmonyInstance.UnpatchSelf();
            LoggerInstance.Error($"Using stock keyboard. {error}");
        }
    }

    // CVR merges each module's menu press with other input sources. Suppress
    // only the keyboard contribution, regardless of which update runs first.
    private static void GuardEscape(CVRInputModule __instance, ref bool __0)
    {
        if (__0 && __instance is CVRInputModule_Keyboard &&
            (escapeFrame == Time.frameCount || (panel != null && Keyboard.current?.escapeKey.wasPressedThisFrame == true)))
            __0 = false;
    }

    private static bool GripEdge(ControllerRay controller, bool down)
    {
        if (!controller || controller.isDesktopRay || controller.isHeadRay) return false;
        var input = CVRInputManager.Instance;
        if (input == null) return false;
        if (controller.hand == CVRHand.Left) return down ? input.gripLeftDown : input.gripLeftUp;
        return down ? input.gripRightDown : input.gripRightUp;
    }

    private static void BeginRay(ControllerRay __instance, out bool __state)
    {
        ray = __instance;
        __state = false;
        if (panel == null || !owner || __instance.uiActive || !__instance.isInteractionRay ||
            __instance.isDesktopRay || __instance.isHeadRay) return;
        // Enable the second hand for this hit only. Outside SwiftKeys, CVR
        // retains its own active hand and menu-switching rules.
        if (((Current.Dragging || Current.Selecting || Current.Scrubbing) && Time.unscaledTime-Current.Last < .35f) || AimedAtKeyboard(__instance))
        {
            __state = true;
            __instance.uiActive = true;
        }
    }

    // CVR can send a synthetic mouse-up in a separate method on ray exit.
    private static void BeginRelease(ControllerRay __instance) => ray = __instance;
    private static void EndRelease() => ray = null;

    private static void BeginLine(ControllerRay __instance, out bool __state)
    {
        __state = false;
        if (panel == null || __instance.uiActive || __instance.isDesktopRay || __instance.isHeadRay) return;
        var hand = __instance.hand == CVRHand.Left ? left : right;
        if (hand.Last == Time.unscaledTime)
        {
            __state = true;
            __instance.uiActive = true;
        }
    }

    private static void EndLine(ControllerRay __instance, bool __state)
    {
        if (__state) __instance.uiActive = false;
    }

    private static bool AimedAtKeyboard(ControllerRay controller)
    {
        var tr = controller.rayDirectionTransform;
        if (!tr) return false;
        var pointer = new Ray(tr.position,tr.TransformDirection(controller.RayDirection));
        return panel.Pose.Project(placement,pointer,out _,out var p) && Inside(p.x,-p.y);
    }

    private static void EndRay(ControllerRay __instance, bool __state)
    {
        if (__state) __instance.uiActive = false;
        ray = null;
    }
    private static bool AllowStock(CVRUIManagerBaseInput __instance) => panel == null || __instance != owner;
    private static void Toggle(CVRUIManagerBaseInput __instance, bool __0)
    {
        if (__0 && __instance is KeyboardManager && panel == null) ReleaseStockMesh();
        if (!__0 && !AllowStock(__instance)) Reset(closing:true);
    }

    // Let CVR set up the callback, cursor, input lock and menu placement first.
    private static void Open(KeyboardManager __instance, object[] __args)
    {
        Reset();
        if (stock || !enabled.Value || (bool)__args[5] || !__instance.IsViewShown) return;
        try
        {
            owner = __instance;
            request = (object[])__args.Clone();
            mainMenu = request[8] is KeyboardManager.OpenSource.MainMenu;
            comms = request[8] is KeyboardManager.OpenSource.TextComms;
            expanded = lastDefault = alwaysFullDesktop.Value;
            if (comms) history.SetWorld(MetaPort.Instance.TimeWorldJoin);
            LoadPlacement();
            edit = new Editor((string)request[0], (int)request[4], (bool)request[6]) { AutoCapitalize = autoCapitalize.Value };
            Rebuild(false);
            var mesh = owner.GetComponent<MeshRenderer>();
            if (!mesh.forceRenderingOff)
            {
                hiddenStock = mesh;
                mesh.forceRenderingOff = true;
            }
        }
        catch (Exception ex)
        {
            Reset();
            mod.LoggerInstance.Error($"Could not display SwiftKeys. Keeping stock keyboard. {ex}");
        }
    }

    private static bool Inside(float x, float y)
    {
        float u = placement.LocalX(x,Layout.Wide), row = placement.PanelY(y,panel.VisibleHeight);
        return u >= 0 && u <= 1 && row >= 0 && row <= panel.VisibleHeight;
    }

    // KeyboardFirst tests the visible surface. Never let the old flat
    // rectangle reclaim a miss behind the rotated keyboard.
    private static void CheckBounds(CohtmlControlledView __1, bool __5, ref bool __result)
    {
        if (panel != null && owner && owner.cohtmlView == __1 && !__5) __result = false;
    }

    // CVR normally picks the nearest HTML view. Match the keyboard's visual
    // priority, retaining the real ray distance and CVR's original pixel units.
    private static bool KeyboardFirst(Ray __0, ref float __1, ref Vector2 __2, ref CohtmlControlledView __result)
    {
        if (panel == null || !owner) return true;
        var view = owner.cohtmlView;
        if (!view || !view.Enabled || !view.AllowInput || !view.FinishedLoading) return true;
        var hand = Current;
        bool captured = (hand.Dragging || hand.Selecting || hand.Scrubbing) && Time.unscaledTime-hand.Last < .35f;
        if (captured && hand.Held == "Move") panel.Pose.Move(placement,__0);
        if (!panel.Pose.Project(placement,__0,out float distance,out var p)) return true;
        if (!captured && !Inside(p.x,-p.y)) return true;
        __1 = distance;
        __2 = new Vector2((p.x+.5f)*view.Width,(.5f-p.y)*view.Height);
        __result = view;
        return false;
    }

    private static void LoadPlacement()
    {
        bool docked = Desktop;
        bool centered = mainMenu || docked;
        placement.Set(centered ? 0 : vrPosition.X.Value,centered ? 0 : vrPosition.Y.Value,docked ? 1 : size.Value);
        placement.SetDepth(centered ? 1 : vrPosition.Depth.Value);
        placement.Shape(docked ? 1 : horizontal.Value,docked ? 1 : vertical.Value);
    }

    private static void SavePlacement()
    {
        // Temporary desktop adjustments leave VR placement unchanged.
        if (Desktop) return;
        if (!mainMenu)
        {
            vrPosition.X.Value = placement.X;
            vrPosition.Y.Value = placement.Y;
            vrPosition.Depth.Value = placement.Depth;
        }
        horizontal.Value = placement.Horizontal;
        vertical.Value = placement.Vertical;
        size.Value = placement.Size;
        mod.prefs.SaveToFile(false);
    }

    private static void Center()
    {
        ClearPointers();
        placement.Set(0,0,1);
        placement.Shape(1,1);
        placement.SetDepth(1);
        Rebuild();
        SavePlacement();
    }

    private static void Rebuild(bool preserveChoices = true)
    {
        ClearPointers();
        var previous = panel?.Pose;
        panel?.Dispose();
        panel = null;
        Panel Create(bool useToolkit) => new Panel(owner.GetComponent<MeshRenderer>(), owner.cohtmlView.transform,
            (string)request[7], (string)request[2], (string)request[3], edit.Multiline,
            Mathf.Clamp(Layout.Wide*placement.Horizontal/placement.Vertical,.85f,2.6f),useToolkit,mainMenu,comms,Mode);
        bool useToolkit = toolkit.Value && !toolkitFailed;
        try { panel = Create(useToolkit); }
        catch (Exception error) when (useToolkit)
        {
            toolkitFailed = true;
            mod.LoggerInstance.Warning($"UI Toolkit unavailable, using Canvas. {error}");
            panel = Create(false);
        }
        if (previous != null && !Desktop) panel.Pose.KeepFrame(previous);
        panel.Place(placement);
        Refresh(alternatives:preserveChoices);
        if (!preserveChoices) panel.StartFade(false);
        mod.LoggerInstance.Msg($"Opened {(toolkit.Value && !toolkitFailed ? "UI Toolkit" : "Canvas")} {panel.Mode} for {request[8]} at {Layout.Wide*placement.Horizontal:0.00}x width, {placement.Vertical:0.00}x height.");
    }

    // CVR starts its closing animation in ToggleView(false). Leave the mesh
    // suppressed until it opens again. Only undo a flag we changed ourselves.
    private static void ReleaseStockMesh()
    {
        if (hiddenStock) hiddenStock.forceRenderingOff = false;
        hiddenStock = null;
    }

    private static void Reset(bool closing = false)
    {
        ClearPointers();
        if (!closing) ReleaseStockMesh();
        closingPanel?.Dispose();
        closingPanel = closing ? panel : null;
        if (closing) closingPanel?.StartFade(true);
        else panel?.Dispose();
        panel = null;
        owner = null;
        edit = null;
        request = null;
        comms = false;
        history.StopBrowsing();
        shift = caps = false;
    }

    private static void Restore()
    {
        if (!owner || request == null) return;
        var target = owner;
        var args = request;
        args[0] = edit.Value;
        Reset();
        if (!target || !target.IsViewShown) return;
        stock = true;
        try { show.Invoke(target,args); }
        finally { stock = false; }
    }

    private static IEnumerable<string> Usernames()
    {
        var manager = CVRPlayerManager.Instance;
        if (manager == null || manager.NetworkPlayers == null) yield break;
        foreach (var player in manager.NetworkPlayers)
            if (player != null) yield return player.Username;
    }

    private static void Refresh(bool changed = false, bool alternatives = false)
    {
        edit.AutoCorrect = autoCorrect.Value;
        edit.Comms = comms;
        if (!alternatives)
        {
            try
            {
                if (!comms || !edit.Mention(Usernames())) edit.Predict(predictor);
            }
            catch (Exception error)
            {
                predictor = null;
                edit.Predict(null);
                mod.LoggerInstance.Warning($"Predictions disabled ({error.GetType().Name}).");
            }
        }
        panel.Refresh(edit,shift,caps);
        if (changed) notify.Invoke(owner,null);
    }

    private static bool Typed(CVRUIManagerBaseInput __instance, char __1)
    {
        if (AllowStock(__instance)) return true;
        if (!char.IsControl(__1) && Keyboard.current?.ctrlKey.isPressed != true)
        {
            CancelPredictions();
            if (__1 == ' ') edit.TapSpace(Time.unscaledTime);
            else edit.TypeKey(__1.ToString(),false,false);
            Refresh(true);
        }
        return false;
    }

    private static void ClearPointers()
    {
        foreach (var hand in pointers) hand.Clear();
    }

    private static void CancelPredictions()
    {
        // A new edit invalidates every older snapshot, including Backspace previews.
        foreach (var hand in pointers)
        {
            if (hand.Selecting) hand.Release();
            else hand.CancelPrediction();
        }
    }

    private static void Highlight()
    {
        if (panel == null) return;
        int corner = -1;
        foreach (var hand in pointers)
        {
            if (hand.Dragging)
            {
                panel.ShowCorner(hand.DragCorner,hand.Held == "Resize");
                panel.Highlight(null,null,null);
                return;
            }
            if (hand.Held == null && hand.Corner >= 0) corner = hand.Corner;
        }
        panel.ShowCorner(corner);
        panel.Highlight(left,right,desktop);
    }

    private static bool Pointer(CohtmlControlledView __0, Vector2 __1, bool __2, bool __3)
    {
        if (panel == null || !owner || owner.cohtmlView != __0) return true;
        try
        {
            var hand = Current;
            float x = __1.x/__0.Width-.5f, y = __1.y/__0.Height-.5f;
            var point = new Vector2(placement.LocalX(x,Layout.Wide)*Panel.Width, placement.PanelY(y,panel.VisibleHeight));
            if (hand.Trace != null)
            {
                hand.SmoothSwipe(point.x,point.y,Time.unscaledTime-hand.Last,__3);
                point = new Vector2(hand.SwipeX,hand.SwipeY);
            }
            int corner = Placement.Corner(point.x,point.y,panel.VisibleHeight);
            string key = corner < 0 ? panel.Hit(point.x,point.y) : null;
            bool letter = key?.Length == 1 && char.IsLetter(key[0]);
            hand.Hover = key;
            hand.Corner = corner;
            hand.Last = Time.unscaledTime;
            bool overlap = false;
            foreach (var other in pointers)
            {
                if (other == hand || other.Held == null) continue;
                if (other.Exclusive)
                {
                    hand.Release();
                    return false;
                }
                overlap = true;
            }
            bool grab = !__3 && hand.Held == null && GripEdge(ray,true);
            if (hand.Held == null && (__2 || grab))
            {
                string gesture = Placement.Gesture(corner,grab,!ray || ray.isDesktopRay,
                    point.y <= 54 && key == null);
                if ((gesture != null || key == "Preview") && overlap) return false;
                bool canFlick = Layout.SymbolHint(key,shift) != null;
                var initial = !overlap && gesture == null && (key == "Space" || canFlick || (letter && swipe.Value && predictor != null))
                    ? edit.Snapshot() : null;
                var deletion = gesture == null && key == "Back" ? new BackspaceDrag(edit,point.x) : null;
                bool upper = edit.Uppercase(shift,caps);
                if (gesture != null) placement.Begin(x,y);
                else if (key == "Preview")
                {
                    CancelPredictions();
                    hand.SelectionAnchor = panel.TextHit(point.x);
                    edit.Select(hand.SelectionAnchor,hand.SelectionAnchor);
                    Refresh();
                }
                else if (key != null)
                {
                    var before = panel;
                    Press(key);
                    if (panel != before) return false;
                }
                hand.Begin(gesture ?? key,point.x,point.y,initial,upper);
                if (gesture == "Move") panel.Pose.BeginMove();
                hand.GripDrag = grab;
                hand.DragCorner = corner;
                hand.Repeat = Time.unscaledTime + .4f;
                hand.Back = deletion;
            }
            if (hand.Selecting)
            {
                if (Math.Abs(point.x-hand.OriginX) >= 8) hand.Extending = true;
                if (hand.Extending)
                {
                    int end = panel.DragText(point.x,hand);
                    if (end != edit.Caret)
                    {
                        edit.Select(hand.SelectionAnchor,end);
                        Refresh();
                    }
                }
                if (__3) hand.Release();
                Highlight();
                return false;
            }
            if (hand.Dragging)
            {
                if (hand.Held == "Resize")
                {
                    placement.Stretch(hand.DragCorner,x,y);
                    panel.Place(placement);
                }
                if (hand.GripDrag ? GripEdge(ray,false) : __3)
                {
                    bool reflow = hand.DragCorner >= 4;
                    hand.Release();
                    SavePlacement();
                    if (reflow) Rebuild();
                }
                Highlight();
                return false;
            }
            var scrub = hand.ScrubSpace(point.x,key == "Space",__3);
            if (scrub != null)
            {
                bool changed = scrub.Value != edit.Value;
                edit = scrub;
                Refresh(changed);
            }
            if (hand.Back != null)
            {
                var preview = hand.Back.Update(point.x);
                if (preview != null)
                {
                    bool changed = preview.Value != edit.Value;
                    edit = preview;
                    Refresh(changed,edit.UnderlineLength > 0);
                }
                if (hand.Back.Active || __2) panel.Trail.Sample(point,__2);
            }
            var symbol = hand.FlickSymbol(point.x,point.y);
            if (symbol != null)
            {
                edit = symbol;
                Refresh(true);
            }
            bool wasSwiping = hand.Swiping;
            if (hand.Track(point.x,point.y,letter ? key : null))
            {
                if (!wasSwiping) panel.Trail.Sample(new Vector2(hand.OriginX,hand.OriginY),true);
                panel.Trail.Sample(point,false);
            }
            if (__3)
            {
                var replacement = hand.FinishSwipe(predictor,caps);
                if (replacement != null)
                {
                    edit = replacement;
                    Refresh(true,true);
                }
            }
            Highlight();
        }
        catch (Exception ex)
        {
            mod.LoggerInstance.Error($"Keyboard input failed ({ex.GetType().Name}). Returning to stock.");
            Restore();
        }
        return false;
    }

    private static void Submit()
    {
        edit.ApplyCorrection(0);
        string message = edit.Value;
        if (!comms || request[1] is not Action<string> callback)
        {
            submit.Invoke(owner,new object[] { message });
            return;
        }
        history.SetWorld(MetaPort.Instance.TimeWorldJoin);
        if (!persistentComms.Value)
        {
            if (string.IsNullOrWhiteSpace(message)) close.Invoke(owner,null);
            else history.Send(message,text => submit.Invoke(owner,new object[] { text }));
            return;
        }
        // CVR's normal submit invokes this callback and then tears down the view
        // and input locks. Keep them until the user explicitly closes Text Comms.
        var current = request;
        if (!history.Send(message,callback) || request != current) return;
        edit = new Editor("",edit.Limit,edit.Multiline) { AutoCapitalize = autoCapitalize.Value };
        shift = false;
        Refresh();
    }

    private static void Press(string key)
    {
        CancelPredictions();
        string before = edit.Value;
        switch (key)
        {
            case "ToggleLayout":
                if (!Desktop) return;
                expanded = !expanded;
                LoadPlacement();
                Rebuild();
                return;
            case "Stock": Restore(); return;
            case "Close": close.Invoke(owner,null); return;
            case "Enter":
            case "Submit": Submit(); return;
            case "Shift": shift = !shift; Refresh(alternatives:true); return;
            case "Caps Lock": caps = !caps; Refresh(alternatives:true); return;
            case "Tab": edit.Insert("\t"); break;
            case "SelectAll": edit.Select(0,edit.Value.Length); break;
            case "Cut":
                if (!edit.Selected) return;
                GUIUtility.systemCopyBuffer = edit.CopyText;
                edit.Move(-1,true);
                break;
            case "Copy": GUIUtility.systemCopyBuffer = edit.CopyText; return;
            case "Paste": edit.Insert(GUIUtility.systemCopyBuffer); break;
            case "Clear": edit = new Editor("",edit.Limit,edit.Multiline) { AutoCapitalize = autoCapitalize.Value }; break;
            case "Back": edit.Move(-1,true); break;
            case "Delete": edit.Move(1,true); break;
            case "Left": edit.Move(-1); break;
            case "Right": edit.Move(1); break;
            case "Older": case "Newer":
                if (!comms) return;
                history.SetWorld(MetaPort.Instance.TimeWorldJoin);
                edit = history.Browse(edit,key == "Older");
                break;
            case "Space": edit.TapSpace(Time.unscaledTime); break;
            case "New line": edit.TypeKey("\n",false,false); break;
            case "pick0": case "pick1": case "pick2":
                int index = key[4]-'0';
                if (index >= edit.Choices.Length) return;
                edit.Choose(index);
                break;
            default:
                edit.TypeKey(key,shift,caps);
                shift = false;
                break;
        }
        Refresh(before != edit.Value);
    }

    public override void OnLateUpdate()
    {
        if (panel != null && owner && owner.IsViewShown) panel.Place(placement);
    }

    public override void OnUpdate()
    {
        menus?.Refresh();
        if (closingPanel != null && closingPanel.Fade(true))
        {
            closingPanel.Dispose();
            closingPanel = null;
        }
        panel?.Fade(false);
        if (loading?.IsCompleted == true)
        {
            if (loading.IsFaulted) LoggerInstance.Warning($"Predictions unavailable. {loading.Exception}");
            else predictor = loading.Result;
            loading = null;
            if (panel != null) Refresh();
        }
        if (panel == null) return;
        if (!owner || !owner.IsViewShown) { Reset(closing:true); return; }
        if (!enabled.Value) { Restore(); return; }
        edit.AutoCorrect = autoCorrect.Value;
        if (edit.AutoCapitalize != autoCapitalize.Value)
        {
            CancelPredictions();
            edit.AutoCapitalize = autoCapitalize.Value;
            Refresh();
        }
        if ((panel.Mode != PanelMode.VR) != Desktop || lastDefault != alwaysFullDesktop.Value)
            expanded = lastDefault = alwaysFullDesktop.Value;
        if (panel.Mode != Mode)
        {
            LoadPlacement();
            try { Rebuild(); }
            catch (Exception error) { LoggerInstance.Error(error); Restore(); }
            return;
        }
        panel.Trail?.Fade();
        bool redraw = false;
        foreach (var hand in pointers)
        {
            float age = Time.unscaledTime-hand.Last;
            if (age > .12f && (hand.Hover != null || hand.Corner >= 0))
            {
                hand.Hover = null;
                hand.Corner = -1;
                redraw = true;
            }
            if (age >= .35f && hand.Held != null)
            {
                if (hand.Dragging) SavePlacement();
                hand.Clear();
                redraw = true;
            }
            if (hand.Held is "Back" or "Left" or "Right" && hand.Back?.PauseRepeat != true &&
                Time.unscaledTime >= hand.Repeat && age < .15f)
            {
                hand.Repeat = Time.unscaledTime + .055f;
                var drag = hand.Back;
                drag?.Repeat(edit);
                Press(hand.Held);
                hand.Back = drag;
            }
        }
        if (redraw) Highlight();
        var k = Keyboard.current;
        if (k == null) return;
        if (k.f9Key.wasPressedThisFrame) { Center(); return; }
        if (k.f8Key.wasPressedThisFrame)
        {
            toolkit.Value = !toolkit.Value;
            toolkitFailed = false;
            try { Rebuild(); mod.prefs.SaveToFile(false); }
            catch (Exception error) { LoggerInstance.Error(error); Restore(); }
            return;
        }
        if (k.escapeKey.wasPressedThisFrame)
        {
            escapeFrame = Time.frameCount;
            Press("Close");
        }
        else if (k.tabKey.wasPressedThisFrame && !k.altKey.isPressed && !k.ctrlKey.isPressed &&
                 !k.shiftKey.isPressed && edit.Choices.Length > 0) Press("pick0");
        else if (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame)
            Press(k.shiftKey.isPressed && edit.Multiline ? "New line" : "Submit");
        else if (k.backspaceKey.wasPressedThisFrame) Press("Back");
        else if (k.deleteKey.wasPressedThisFrame) Press("Delete");
        else if (k.leftArrowKey.wasPressedThisFrame) Press("Left");
        else if (k.rightArrowKey.wasPressedThisFrame) Press("Right");
        else if (comms && k.upArrowKey.wasPressedThisFrame) Press("Older");
        else if (comms && k.downArrowKey.wasPressedThisFrame) Press("Newer");
        else if (k.ctrlKey.isPressed && k.vKey.wasPressedThisFrame) Press("Paste");
        else if (k.ctrlKey.isPressed && k.cKey.wasPressedThisFrame) Press("Copy");
        else if (k.ctrlKey.isPressed && k.aKey.wasPressedThisFrame) Press("SelectAll");
        else if (k.ctrlKey.isPressed && k.xKey.wasPressedThisFrame) Press("Cut");
    }

    private void SavePreferences()
    {
        try { prefs.SaveToFile(false); }
        catch (Exception ex) { LoggerInstance.Warning($"Could not save SwiftKeys preferences: {ex.Message}"); }
    }

    public override void OnDeinitializeMelon()
    {
        try { Restore(); }
        finally
        {
            ReleaseStockMesh();
            closingPanel?.Dispose();
            closingPanel = null;
            history.Clear();
            try { HarmonyInstance.UnpatchSelf(); }
            catch (Exception ex) { LoggerInstance.Warning($"Could not remove keyboard hooks: {ex.Message}"); }
            menus = null;
            if (prefs != null)
            {
                SavePreferences();
                if (MelonPreferences.Categories.Remove(prefs))
                    LoggerInstance.Msg("Released SwiftKeys preference category.");
                prefs = null;
            }
            predictor = null;
            loading = null;
            ray = null;
            mod = null;
        }
    }
}
