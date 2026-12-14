using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using Il2CppInterop.Runtime;
using Il2CppTMPro;
using MelonLoader;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Operation = Il2Cpp.ContextUIAvailableToolsPanel.UsableItemsOperation;

namespace TestTrailer
{
    // The campfire and the repair kit out of the trailer (0.0.50, the owner's idea of 11 December 2026). With this
    // player's own trailer hitched, or parked near the car, the game's tools screen (StateSelectTool) has two icons more
    // at the end of this player's car's panel: the game's own campfire and repair kit, under each how many are left in the
    // trailer. They open the game's own camp tool and repair screen through the panel's own PerformOperation, with item
    // id 0: the id is only what the game takes out of the car's inventory once the camp stands or the car is repaired
    // (CarInventory.RPC_ConsumeItem, read in the build of 5 December 2026: the slot holding that id is emptied; an empty
    // slot holds 0), so nothing of the car's is spent, and the 0 tells a camp and a repair of ours from the game's. The
    // car's slots, its inventory and the save are not touched; what was used is kept in our own file (SuppliesFile).
    // Refilled where the game refills the car's tools: at points of interest and cabins.
    internal static class Pantry
    {
        private const float Reach = 15f;
        private const float Dimmed = 0.35f;
        private const string CampName = "TrailerCampfire", KitName = "TrailerRepairKit";
        private static readonly int[] StandardNights = { 3, 4, 6 }, StandardKits = { 2, 3, 5 };
        private static MelonPreferences_Entry<bool> _on;
        private static MelonPreferences_Entry<string> _nights, _kits;
        private static SuppliesFile _file;
        private static bool _ready;
        private static readonly HashSet<string> Told = new();

        private sealed class Icon
        {
            public bool Camp;
            public ContextUIAvailableToolsPanel Panel;
            public ContextUIAvailableToolIcon Tool;
            public UIButtonSelector Button;
            public TextMeshProUGUI Label;
            public Color Bright;
        }

        private static readonly Dictionary<(IntPtr panel, bool camp), Icon> Placed = new();
        private static Action<UIButtonSelector> _pressedManaged;
        private static Il2CppSystem.Action<UIButtonSelector> _pressed;

        private static SuppliesFile Kept => _file ??= new SuppliesFile(Store.Folder, w => MelonLogger.Warning("Test Trailer: " + w));
        private static Supplies Used => Kept.Of(Trailer.Profile);

        public static void Apply(HarmonyLib.Harmony harmony, MelonPreferences_Category prefs)
        {
            _on = prefs.CreateEntry("TrailerTools", true,
                description: "The campfire and the repair kit out of the trailer, on the game's tools screen; false: none");
            _nights = prefs.CreateEntry("TrailerNights", "3, 4, 6",
                description: "How many campfires the trailers S, M and L carry");
            _kits = prefs.CreateEntry("TrailerRepairKits", "2, 3, 5",
                description: "How many repair kits the trailers S, M and L carry");
            try
            {
                // the counting first: without it nothing would ever run out, and no icon is shown
                _ready = Patch(harmony, typeof(StateCampTool), nameof(StateCampTool.PerformObjectPlacement), nameof(CampMade))
                    && Patch(harmony, typeof(StateCarRepair), nameof(StateCarRepair.HealPlayer), nameof(Repaired))
                    && Patch(harmony, typeof(CarNetworkedMaterialManager), nameof(CarNetworkedMaterialManager.CleanOnPointOfInterestArrival), nameof(Arrived))
                    && Patch(harmony, typeof(ContextUIAvailableToolsPanel), nameof(ContextUIAvailableToolsPanel.Initialize), nameof(Initialized));
                MelonLogger.Msg($"Test Trailer: trailer tools: {(_ready ? $"on the tools screen (nights S, M, L: {_nights.Value}; repair kits: {_kits.Value}; TrailerTools {_on.Value})" : "not available in this build of the game")}");
            }
            catch (Exception e)
            {
                _ready = false;
                MelonLogger.Warning($"Test Trailer: trailer tools not available ({e.GetType().Name}: {e.Message})");
            }
        }

        private static bool Patch(HarmonyLib.Harmony harmony, Type type, string method, string postfix)
        {
            var target = AccessTools.Method(type, method);
            if (target == null)
            {
                MelonLogger.Warning($"Test Trailer: trailer tools: {type.Name}.{method} not found");
                return false;
            }
            // last of all the mods': RealFuel and TireShop put icons of their own on the same row and link them to the
            // game's last tool (0.0.50 came before them, and the stick went past its icons)
            harmony.Patch(target, postfix: new HarmonyMethod(typeof(Pantry), postfix) { priority = Priority.Last });
            return true;
        }

        // --- what is used and refilled -----------------------------------------------------------------------------------
        private static void CampMade(StateCampTool __instance)
        {
            try
            {
                if (__instance is not null && __instance.consumableItemId == 0u)
                    Spend(true);
            }
            catch (Exception e)
            {
                Once.Warn("trailer camp used", $"trailer tools: a night not counted: {e.Message}");
            }
        }

        private static void Repaired(StateCarRepair __instance)
        {
            try
            {
                if (__instance is not null && __instance.repairKitID == 0u)
                    Spend(false);
            }
            catch (Exception e)
            {
                Once.Warn("trailer kit used", $"trailer tools: a repair not counted: {e.Message}");
            }
        }

        private static void Spend(bool camp)
        {
            var used = Used;
            if (camp)
                used.Nights++;
            else
                used.Kits++;
            Kept.Save();
            string size = Trailer.OwnRig?.Preset.Name;
            int left = Left(camp, size);
            MelonLogger.Msg($"Test Trailer: trailer tools: a {(camp ? "campfire" : "repair kit")} out of the {size ?? "?"}, {left} left");
            // whole sentences, so tools/check.py finds each in the Chinese table (spec 58)
            if (camp)
                Look.Say(left == 1 ? $"Trailer: {left} night left" : $"Trailer: {left} nights left");
            else
                Look.Say(left == 1 ? $"Trailer: {left} repair kit left" : $"Trailer: {left} repair kits left");
        }

        // The game cleans this player's car at a point of interest or a cabin, and refills its tools with it
        private static void Arrived(CarNetworkedMaterialManager __instance)
        {
            try
            {
                if (__instance is null || !__instance.HasInputAuthority || !Used.Any)
                    return;
                Used.Nights = Used.Kits = 0;
                Kept.Save();
                MelonLogger.Msg("Test Trailer: trailer tools: refilled (a point of interest or a cabin)");
                if (Trailer.OwnRig != null)
                    Look.Say("Trailer restocked");
            }
            catch (Exception e)
            {
                Once.Warn("trailer tools refilled", $"trailer tools: not refilled: {e.Message}");
            }
        }

        private static int Left(bool camp, string size)
        {
            var used = Used;
            return camp ? Supplies.Left(Supplies.Carried(_nights.Value, StandardNights, size), used.Nights)
                : Supplies.Left(Supplies.Carried(_kits.Value, StandardKits, size), used.Kits);
        }

        // This player's own trailer, hitched or standing near the car; null: none to take anything from
        private static string Near()
        {
            var rig = Trailer.OwnRig;
            if (!_ready || !_on.Value || rig == null || rig.Gone)
                return null;
            if (rig.Hitched || (rig.IsGhost && !rig.GhostParked))
                return rig.Preset.Name;
            var car = Cars.Mine();
            return car != null && rig.Root != null && Vector3.Distance(car.Root.position, rig.Place) <= Reach ? rig.Preset.Name : null;
        }

        // --- the icons on the tools screen ---------------------------------------------------------------------------------
        // ContextUIAvailableToolsPanel.Initialize (postfix): a car's panel is filled
        private static void Initialized(ContextUIAvailableToolsPanel __instance)
        {
            if (__instance is null)
                return;
            foreach (bool camp in new[] { true, false })
            {
                try
                {
                    Place(__instance, camp);
                }
                catch (Exception e)
                {
                    _ready = false;
                    MelonLogger.Error($"Test Trailer: trailer tools: the tools screen's icons failed, none from now on: {e}");
                    Remove(__instance);
                    return;
                }
            }
            try
            {
                // spec 56: this player's car's panel on the tools screen, with or without our icons – the stick's row for
                // every mod's icons, and a start for it when the game chose none
                if (!Own(__instance) || __instance.GetComponentInParent<CarHealthUI>() != null)
                    return;
                Link(__instance);
                _link = __instance;
            }
            catch (Exception e)
            {
                Once.Warn("trailer tools row", $"trailer tools: the row not linked for the stick: {e.Message}");
            }
        }

        private static bool Shown(ContextUIAvailableToolsPanel panel, bool camp) =>
            Placed.TryGetValue((panel.Pointer, camp), out var icon) && Alive(icon.Tool) && icon.Tool.gameObject.activeSelf;

        private static void Place(ContextUIAvailableToolsPanel panel, bool camp)
        {
            Placed.TryGetValue((panel.Pointer, camp), out var icon);
            string size = Own(panel) && panel.GetComponentInParent<CarHealthUI>() == null ? Near() : null;
            var item = size != null ? Item(panel, camp) : null;
            var icons = panel.AvailableToolIcons;
            if (item == null || icons == null || icons.Count == 0 || !Alive(icons[0]))
            {
                if (size != null)
                    Tell("no item", $"trailer tools: no {(item == null ? "item of the game's" : "tool icon")} to show on the tools screen: no icons");
                if (icon != null && Alive(icon.Tool))
                    icon.Tool.gameObject.SetActive(false);
                return;
            }
            if (_pressed is null)
            {
                _pressedManaged = Pressed;
                _pressed = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<UIButtonSelector>>(_pressedManaged);
            }
            var template = icons[0];
            if (icon == null || !Alive(icon.Tool))
            {
                var go = UnityEngine.Object.Instantiate(template.gameObject, template.transform.parent, false);
                go.name = camp ? CampName : KitName;
                var tool = go.GetComponent<ContextUIAvailableToolIcon>();
                if (tool == null)
                {
                    UnityEngine.Object.Destroy(go);
                    Tell("no icon component", "trailer tools: the copy of a tool icon has no ContextUIAvailableToolIcon: no icons");
                    return;
                }
                icon = new Icon { Camp = camp, Panel = panel, Tool = tool, Button = tool.Button, Label = AddLabel(tool) };
                if (Alive(tool.MainImage))
                    icon.Bright = tool.MainImage.color;
                Placed[(panel.Pointer, camp)] = icon;
                MelonLogger.Msg($"Test Trailer: trailer tools: the {(camp ? "campfire" : "repair kit")}'s icon placed after {icons.Count} tool icon(s), laid out by " +
                                $"{(template.transform.parent.GetComponent<LayoutGroup>() != null ? "the panel's layout group" : "the mod")}");
            }
            icon.Tool.transform.SetAsLastSibling();
            icon.Tool.gameObject.SetActive(true);
            int left = Left(camp, size);
            if (Alive(icon.Tool.MainImage))
            {
                icon.Tool.MainImage.sprite = item.Icon;
                icon.Tool.MainImage.color = new Color(icon.Bright.r, icon.Bright.g, icon.Bright.b, left > 0 ? 1f : Dimmed);
            }
            if (Alive(icon.Tool.StatusImage))
                icon.Tool.StatusImage.enabled = false;
            if (Alive(icon.Button))
            {
                icon.Button.OnPointerClickOrSubmit = _pressed;
                icon.Button.interactable = true;
            }
            if (icon.Label != null)
                icon.Label.text = "×" + left;
            Lay(icon, icons);
        }

        // The game's own item behind an operation of the panel's: its picture
        private static InventoryItemScriptableObject Item(ContextUIAvailableToolsPanel panel, bool camp)
        {
            var wanted = Doing(camp);
            var couples = panel.usableItemOperations;
            if (couples == null)
                return null;
            foreach (var couple in couples)
                if (couple != null && couple.Operation == wanted && couple.ScriptableObject != null)
                    return couple.ScriptableObject;
            return null;
        }

        private static Operation Doing(bool camp) => camp ? Operation.OpenCampUI : Operation.OpenRepairingUI;

        private static void Pressed(UIButtonSelector button)
        {
            try
            {
                Icon icon = null;
                foreach (var placed in Placed.Values)
                    if (Alive(placed.Button) && button is not null && placed.Button.Pointer == button.Pointer)
                        icon = placed;
                if (icon == null || !Alive(icon.Panel))
                    return;
                string size = Near();
                if (size == null)
                {
                    Look.Say("Move within 15 m of your trailer");
                    return;
                }
                if (Left(icon.Camp, size) <= 0)
                {
                    Look.Say(icon.Camp ? "No nights left in the trailer: restocked at points of interest and cabins"
                                       : "No repair kits left in the trailer: restocked at points of interest and cabins");
                    return;
                }
                if (!icon.Camp && icon.Panel.carDamageSystem == null)
                    return;
                MelonLogger.Msg($"Test Trailer: trailer tools: the {(icon.Camp ? "campfire" : "repair kit")} taken from the {size} ({Left(icon.Camp, size)} in it)");
                icon.Panel.PerformOperation(Doing(icon.Camp), 0u);
            }
            catch (Exception e)
            {
                Once.Warn("trailer tool pressed", $"trailer tools: {e}");
            }
        }

        // This player's car's panel: its player is this one (alone, the one car is)
        private static bool Own(ContextUIAvailableToolsPanel panel)
        {
            try
            {
                return panel.currentPlayerRef.PlayerId == OverlandNetworkRunner.LocalPlayerRef.PlayerId;
            }
            catch (Exception)
            {
                return true;
            }
        }

        // Where an icon stands when the panel has no layout group: a step right of the one before it, the step between the
        // panel's first two
        private static void Lay(Icon icon, Il2CppSystem.Collections.Generic.List<ContextUIAvailableToolIcon> icons)
        {
            var parent = icon.Tool.transform.parent;
            if (parent == null || parent.GetComponent<LayoutGroup>() != null)
                return;
            var before = Before(icon);
            var last = before != null ? before.GetComponent<RectTransform>() : null;
            var first = icons[0].GetComponent<RectTransform>();
            var second = icons.Count > 1 && Alive(icons[1]) ? icons[1].GetComponent<RectTransform>() : null;
            if (last == null || first == null)
                return;
            Vector2 step = second != null && second.anchoredPosition != first.anchoredPosition
                ? second.anchoredPosition - first.anchoredPosition
                : new Vector2(first.rect.width * 1.15f, 0f);
            icon.Tool.GetComponent<RectTransform>().anchoredPosition = last.anchoredPosition + step;
        }

        // The icon shown just before it: the panel's last tool, or another mod's put there
        private static ContextUIAvailableToolIcon Before(Icon icon)
        {
            var t = icon.Tool.transform;
            var parent = t.parent;
            ContextUIAvailableToolIcon last = null;
            for (int i = 0; parent != null && i < parent.childCount; i++)
            {
                var child = parent.GetChild(i);
                if (child == null || child.Pointer == t.Pointer)
                    break;
                var other = child.GetComponent<ContextUIAvailableToolIcon>();
                if (other != null && child.gameObject.activeSelf && Alive(other.Button) && other.Button.IsInteractable())
                    last = other;
            }
            return last;
        }

        // The stick's way along the whole row, whoever put an icon there: every icon that can be chosen to the next one and
        // back, round from the last to the first as the game's own; up and down from ours as from the game's first
        private static void Link(ContextUIAvailableToolsPanel panel)
        {
            var icons = panel.AvailableToolIcons;
            if (icons == null || icons.Count == 0 || !Alive(icons[0]))
                return;
            var parent = icons[0].transform.parent;
            var row = new List<UIButtonSelector>();
            var names = new List<string>();
            for (int i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i);
                var icon = child != null ? child.GetComponent<ContextUIAvailableToolIcon>() : null;
                if (icon == null || !child.gameObject.activeSelf || !Alive(icon.Button) || !icon.Button.IsInteractable())
                    continue;
                row.Add(icon.Button);
                names.Add(child.name);
            }
            for (int i = 0; row.Count > 1 && i < row.Count; i++)
            {
                var nav = row[i].navigation;
                var first = row[0].navigation;
                nav.mode = Navigation.Mode.Explicit;
                nav.selectOnLeft = row[(i + row.Count - 1) % row.Count];
                nav.selectOnRight = row[(i + 1) % row.Count];
                if (names[i] == CampName || names[i] == KitName)
                {
                    nav.selectOnUp = first.selectOnUp;
                    nav.selectOnDown = first.selectOnDown;
                }
                row[i].navigation = nav;
            }
            if (row.Count > 0)
                Tell("row", $"trailer tools: the row the stick goes along: {string.Join(" | ", names)}");
            Start(row, names);
        }

        // Spec 56: the game puts the stick on the first tool in the car's slots (ContextUIAvailableToolsPanel.Initialize, the
        // beta of 5 December 2026: EventSystem.SetSelectedGameObject on the first of the slots that hold an item) – and on
        // nothing when every slot is empty. Then the stick could not reach the chains, the jerry can or the trailer's
        // campfire and repair kit (a friend's report, 13 December 2026). Nothing chosen, or a choice that went dark: the
        // first icon of the row
        private static void Start(List<UIButtonSelector> row, List<string> names)
        {
            // only on the open tools screen: the panel is filled again when a slot changes, also while driving
            if (row.Count == 0 || !row[0].gameObject.activeInHierarchy)
                return;
            var events = EventSystem.current;
            if (events == null)
                return;
            var chosen = events.currentSelectedGameObject;
            var selectable = chosen != null ? chosen.GetComponent<Selectable>() : null;
            if (selectable != null && chosen.activeInHierarchy && selectable.isActiveAndEnabled && selectable.IsInteractable())
                return;
            events.SetSelectedGameObject(row[0].gameObject);
            MelonLogger.Msg($"Test Trailer: trailer tools: the stick had nothing to start from ({(chosen == null ? "nothing chosen: no tool in the car's slots" : $"'{chosen.name}' can no longer be chosen")}): put on '{names[0]}'");
        }

        // The frame after a panel was filled, once more: whatever was linked anew meanwhile
        private static ContextUIAvailableToolsPanel _link;

        public static void Tick()
        {
            if (_link is null)
                return;
            var panel = _link;
            _link = null;
            if (Alive(panel) && panel.isActiveAndEnabled)
                Link(panel);
        }

        // How many are left, small, at the icon's foot, in the HUD row's font
        private static TextMeshProUGUI AddLabel(ContextUIAvailableToolIcon icon)
        {
            var like = HUDManager.Instance?.drivingModeSelector?.Text4L;
            if (like == null)
                return null;
            var holder = new GameObject("TrailerToolLabel") { layer = icon.gameObject.layer };
            holder.SetActive(false);
            var rect = holder.AddComponent<RectTransform>();
            rect.SetParent(icon.transform, false);
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(1f, 0.32f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            rect.anchoredPosition = new Vector2(0f, -0.06f * icon.GetComponent<RectTransform>().rect.height);
            var label = holder.AddComponent<TextMeshProUGUI>();
            label.font = like.font;
            label.fontSharedMaterial = like.fontSharedMaterial;
            holder.SetActive(true);
            label.enableAutoSizing = true;
            label.fontSizeMin = 6f;
            label.fontSizeMax = 40f;
            label.color = Color.white;
            label.alignment = TextAlignmentOptions.Bottom;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.raycastTarget = false;
            label.richText = false;
            return label;
        }

        // After a failure: the icons off the panel, the screen as the game made it
        private static void Remove(ContextUIAvailableToolsPanel panel)
        {
            foreach (bool camp in new[] { true, false })
            {
                try
                {
                    if (Placed.Remove((panel.Pointer, camp), out var icon) && Alive(icon.Tool))
                        UnityEngine.Object.Destroy(icon.Tool.gameObject);
                }
                catch (Exception)
                {
                    // nothing may escape into the game's screen
                }
            }
        }

        private static bool Alive(UnityEngine.Object o) => o is not null && !o.WasCollected && o != null;

        private static void Tell(string key, string line)
        {
            if (Told.Add(key))
                MelonLogger.Msg("Test Trailer: " + line);
        }
    }
}
