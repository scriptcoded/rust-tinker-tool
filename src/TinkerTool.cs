using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json;
using Oxide.Core.Plugins;
using Oxide.Game.Rust.Cui;
using UnityEngine;

namespace Oxide.Plugins
{
    [Info("Tinker Tool", "ScriptCoded", "1.0.0")]
    [Description("Move, rotate and scale placed objects with in-game handles")]
    public class TinkerTool : RustPlugin
    {
        // ---- Configuration ----
        private class Configuration
        {
            [JsonProperty("Selection range (metres)")] public float SelectRange = 20f;
            [JsonProperty("Surface snap on by default")] public bool SurfaceSnap = true;
            [JsonProperty("Surface snap range (metres)")] public float SurfaceRange = 30f;
            [JsonProperty("Move snap step (metres)")] public float MoveSnap = 0.1f;
            [JsonProperty("Rotation snap step (degrees)")] public float AngleSnap = 5f;
            [JsonProperty("Scale snap step")] public float ScaleSnap = 0.1f;
            [JsonProperty("Fine adjust factor (Ctrl)")] public float FineGain = 0.2f;
            [JsonProperty("Hold to reset (seconds)")] public float ResetSeconds = 0.75f;
            [JsonProperty("Smallest scale")] public float MinScale = 0.001f;
            [JsonProperty("Largest scale")] public float MaxScale = 10f;
            [JsonProperty("Most handle redraws per second (5 to 30)")] public float MaxRedraws = 30f;

            [JsonProperty("Seconds between duplicates")] public float DuplicateCooldown = 1f;
            [JsonProperty("Menu background blur material (asset path)")]
            public string BlurMaterial = "assets/content/ui/uibackgroundblur.mat";

            // Zero or negative steps and scales would break the maths
            public void Sanitize() {
                SelectRange = Mathf.Max(SelectRange, 1f);
                SurfaceRange = Mathf.Max(SurfaceRange, 1f);
                MoveSnap = Mathf.Max(MoveSnap, 0.001f);
                AngleSnap = Mathf.Max(AngleSnap, 0.1f);
                ScaleSnap = Mathf.Max(ScaleSnap, 0.001f);
                FineGain = Mathf.Clamp(FineGain, 0.01f, 1f);
                ResetSeconds = Mathf.Max(ResetSeconds, 0.4f); // longer than a tap
                MinScale = Mathf.Max(MinScale, 0.001f);
                MaxScale = Mathf.Max(MaxScale, 1f);
                MaxRedraws = Mathf.Clamp(MaxRedraws, 5f, 30f);
                DuplicateCooldown = Mathf.Max(DuplicateCooldown, 0f);
            }
        }

        private static Configuration config = new Configuration();

        protected override void LoadConfig() {
            base.LoadConfig();
            try {
                config = Config.ReadObject<Configuration>() ?? new Configuration();
            } catch {
                PrintWarning("The configuration file is invalid; using the defaults and leaving the file as it is");
                config = new Configuration();
                return;
            }
            config.Sanitize();
            SaveConfig(); // adds settings that are new in this version
        }

        protected override void LoadDefaultConfig() => config = new Configuration();

        protected override void SaveConfig() => Config.WriteObject(config, true);

        // ---- Text, translatable through oxide/lang ----
        protected override void LoadDefaultMessages() => lang.RegisterMessages(new Dictionary<string, string> {
            ["NoPermission"] = "You don't have permission to use the Tinker Tool",
            ["Usage"] = "Usage: /tinker, or /tinker mode, drop or rate",
            ["NoTool"] = "Could not create the tool",
            ["Given"] = "Given: Pipe Tool named {0}",
            ["NotMoved"] = "It hasn't been moved",
            ["NoScaleManager"] = "Entity Scale Manager isn't loaded",
            ["Cooldown"] = "Wait a moment before duplicating again",
            ["NoDuplicate"] = "This can't be duplicated",
            ["SelectFirst"] = "Select an object first",
            ["Rate"] = "Redraw {0}/s, server {1} fps, {2} selection(s), {3} ms per pass",
            ["Reset.X"] = "Resetting X position",
            ["Reset.Y"] = "Resetting Y position",
            ["Reset.Z"] = "Resetting Z position",
            ["Reset.XY"] = "Resetting XY position",
            ["Reset.XZ"] = "Resetting XZ position",
            ["Reset.YZ"] = "Resetting YZ position",
            ["Reset.RotateX"] = "Resetting X rotation",
            ["Reset.RotateY"] = "Resetting Y rotation",
            ["Reset.RotateZ"] = "Resetting Z rotation",
            ["Reset.ScaleX"] = "Resetting X scale",
            ["Reset.ScaleY"] = "Resetting Y scale",
            ["Reset.ScaleZ"] = "Resetting Z scale",
            ["Reset.ScaleXY"] = "Resetting XY scale",
            ["Reset.ScaleXZ"] = "Resetting XZ scale",
            ["Reset.ScaleYZ"] = "Resetting YZ scale",
            ["Reset.ScaleAll"] = "Resetting scale",
            ["Reset.Free"] = "Resetting everything",
            ["Title"] = "TINKER TOOL",
            ["Selected"] = "Selected",
            ["Nothing"] = "Nothing",
            ["FreePoint"] = "Free point",
            ["Mode"] = "Mode",
            ["Pivot"] = "Pivot",
            ["World"] = "World",
            ["Local"] = "Local",
            ["Scale"] = "Scale",
            ["Origin"] = "Origin",
            ["Center"] = "Center",
            ["Click"] = "Click",
            ["SelectObject"] = "Select object",
            ["Release"] = "Release",
            ["Finish"] = "Finish",
            ["Shift"] = "Shift",
            ["Snap"] = "Snap",
            ["Ctrl"] = "Ctrl",
            ["FineAdjust"] = "Fine adjust",
            ["Hold"] = "Hold",
            ["Reset"] = "Reset",
            ["Cancel"] = "Cancel",
            ["LeftDrag"] = "Left drag",
            ["MoveRotate"] = "Move / rotate",
            ["RightClick"] = "Right click",
            ["Menu"] = "Menu",
            ["RightHold"] = "Right hold",
            ["ResetHandle"] = "Reset handle",
            ["ReloadKey"] = "R",
            ["NextMode"] = "Next mode",
            ["ClickAway"] = "Click away",
            ["Deselect"] = "Deselect",
            ["HeadingMode"] = "MODE",
            ["HeadingPivot"] = "PIVOT",
            ["HeadingActions"] = "ACTIONS",
            ["HeadingPaste"] = "PASTE",
            ["HeadingReset"] = "RESET",
            ["Drop"] = "Drop to ground",
            ["Copy"] = "Copy",
            ["CopySettings"] = "Copy settings",
            ["Duplicate"] = "Duplicate",
            ["SnapOn"] = "Surface snap on",
            ["SnapOff"] = "Surface snap off",
            ["Delete"] = "Delete",
            ["ConfirmDelete"] = "Confirm delete",
            ["Height"] = "Height",
            ["Rotation"] = "Rotation",
            ["Position"] = "Position",
            ["Close"] = "Close",
        }, this);

        private string T(BasePlayer player, string key) => lang.GetMessage(key, this, player.UserIDString);

        private void Reply(BasePlayer player, string key) => SendReply(player, T(player, key));

        // ---- Permissions ----
        // use: edit things you placed yourself.  any: edit everything.
        // duplicate: make copies, which creates objects for free.  delete: remove objects for good.
        // Duplicate and delete only work on what use or any lets you edit.  Server admins have all four.
        private const string UsePermission = "tinkertool.use";
        private const string AnyPermission = "tinkertool.any";

        private const string DuplicatePermission = "tinkertool.duplicate";
        private const string DeletePermission = "tinkertool.delete";

        private void Init() {
            permission.RegisterPermission(DuplicatePermission, this);
            permission.RegisterPermission(DeletePermission, this);
            permission.RegisterPermission(UsePermission, this);
            permission.RegisterPermission(AnyPermission, this);
        }

        private bool Has(BasePlayer player, string name) =>
            player.IsAdmin || permission.UserHasPermission(player.UserIDString, name);

        private bool CanUse(BasePlayer player) => Has(player, UsePermission) || Has(player, AnyPermission);

        // Never editable, by anyone. Building blocks don't update live on clients, and loot
        // (dropped items, bags, corpses) could be carried through walls.
        private static bool IsExcluded(BaseEntity entity) =>
            entity is BuildingBlock || entity is WorldItem || entity is DroppedItemContainer || entity is BaseCorpse;

        private bool CanEdit(BasePlayer player, BaseEntity entity) => !IsExcluded(entity) &&
            (Has(player, AnyPermission) || (Has(player, UsePermission) && entity.OwnerID == player.userID));

        // For typed commands: says why nothing happens
        private bool Allowed(BasePlayer player) {
            if (CanUse(player)) return true;
            Reply(player, "NoPermission");
            return false;
        }

        // ---- Gizmo ----
        // The "gizmo" is the set of handles on the selected object.
        // Hold left click on a handle and look around to drag it.

        private enum Handle { None, X, Y, Z, XY, XZ, YZ, Free, RotateX, RotateY, RotateZ, ScaleX, ScaleY, ScaleZ, ScaleAll, ScaleXY, ScaleXZ, ScaleYZ }

        private class Gizmo
        {
            public BaseEntity Entity = null!; // unset for a free point
            public bool HasEntity => Entity is object; // still true once the entity is destroyed
            public Vector3 Position;
            public float Size = 1f;
            public Quaternion Frame = Quaternion.identity; // which way the handles point
            public Handle Hover, Active;
            public Vector3 StartPosition, StartHit, DragNormal;
            public Quaternion StartRotation;
            public Vector3 Grab, Tangent;  // where a ring was grabbed, and which way it turns there
            public Vector3 StartArm; // from the middle of the ring to where the aim first crossed it
            public bool ByAngle;     // false when the ring was grabbed edge-on
            public Vector3 TurnAxis;
            public Vector3 FanStart;       // towards the middle of the grabbed arrow, as it was
            public float Angle;
            public float TurnSize;
            public Vector3 ScaleDirection, StartScale, CurrentScale;
            public float GrabDistance;
            public bool ScaleMode;
            public bool Changed;           // the drag has altered the entity
            public Vector3 PivotOffset, LocalPivot; // gizmo position relative to the entity, at drag start
            public bool Snap;              // shift is held during a drag
            public float Gain = 1f;        // below 1 while ctrl is held, for fine adjustment
            // How far the aim has moved the drag, before and after the gain
            public Vector3 RawMove, Move;
            public float RawAngle, Turn, RawOffset, Offset;
            public float EyeHeight;        // eyes above feet on the last drag tick
            public Vector3 Aim;            // last tick's aim, for uniform scaling
            public bool FrameTurns;        // local space: the handles already rotate with the object
            // What was last drawn, to tell whether an idle redraw is enough
            public (Vector3, Quaternion, bool, Handle, Quaternion, Vector3) Drawn;
            public float DrawnSize, NextIdleDraw;
            public bool LongLived;          // slow-expiring shapes are on screen
            public Handle Resetting;      // handle being held with right click
            public float ResetAt;
            public Vector3? FreeHome;     // where a free point started
        }

        private static float Redraw => 1f / config.MaxRedraws;
        // An idle gizmo is redrawn less often, with shapes that last long enough to bridge the gap
        private const float IdleRedraw = 0.45f, IdleLifetime = 0.52f;
        private readonly Dictionary<BasePlayer, Gizmo> gizmos = new Dictionary<BasePlayer, Gizmo>();

        // Input and hit hooks fire constantly, so they're only on while somebody has the tool out
        private bool listening = true, watchingKills = true; // loaded plugins start subscribed

        private void Listen(bool wanted) {
            if (wanted == listening) return;
            listening = wanted;
            if (wanted) { Subscribe(nameof(OnPlayerInput)); Subscribe(nameof(OnHammerHit)); Subscribe(nameof(CanUseWire)); }
            else { Unsubscribe(nameof(OnPlayerInput)); Unsubscribe(nameof(OnHammerHit)); Unsubscribe(nameof(CanUseWire)); }
        }

        // Only needed to forget where removed objects started
        private void WatchKills(bool wanted) {
            if (wanted == watchingKills) return;
            watchingKills = wanted;
            if (wanted) Subscribe(nameof(OnEntityKill));
            else Unsubscribe(nameof(OnEntityKill));
        }

        private void OnServerInitialized() {
            Listen(false);
            WatchKills(false);
            StoreIcons();
            timer.Every(Redraw, DrawGizmos);
            timer.Every(0.2f, UpdateHuds);
        }

        // R cycles World, Local and Scale. Anyone not listed is in World.
        private enum Mode { World, Local, Scale }
        private readonly Dictionary<BasePlayer, Mode> modes = new Dictionary<BasePlayer, Mode>();

        // Players whose gizmo sits at the object's center instead of its origin
        private readonly HashSet<BasePlayer> centerPivot = new HashSet<BasePlayer>();

        // Rotating or scaling turns the object about its origin; this moves it back so the pivot stays put
        private static void KeepPivot(Gizmo g, Vector3 localPivot) =>
            g.Entity.transform.position += g.Position - g.Entity.transform.TransformPoint(localPivot);

        // Players who flipped surface snap away from the configured default
        private readonly HashSet<BasePlayer> surfaceSnapToggled = new HashSet<BasePlayer>();

        private bool Snapping(BasePlayer player) => config.SurfaceSnap != surfaceSnapToggled.Contains(player);

        // Scaling is done by Entity Scale Manager; without it everything to do with scale is switched off
        private bool CanScale => EntityScaleManager != null;

        private Mode ModeOf(BasePlayer player) =>
            modes.TryGetValue(player, out var mode) && (mode != Mode.Scale || CanScale) ? mode : Mode.World;

        private void OnPlayerDisconnected(BasePlayer player) {
            gizmos.Remove(player);
            modes.Remove(player);
            centerPivot.Remove(player);
            clipboard.Remove(player);
            nextDuplicate.Remove(player);
            surfaceSnapToggled.Remove(player);
            huds.Remove(player);
            openMenus.Remove(player);
        }

        private void NextMode(BasePlayer player) {
            var mode = (Mode)(((int)ModeOf(player) + 1) % (CanScale ? 3 : 2));
            modes[player] = mode;
            // An open menu shows the mode, so it is rebuilt
            if (openMenus.Contains(player) && gizmos.TryGetValue(player, out var g)) OpenMenu(player, g);
        }

        // Also runs during a drag, so the handles turn with the object in local space.
        // Scale handles always follow the object, because that's how scale is applied.
        private void UpdateFrame(BasePlayer player, Gizmo g) {
            var mode = ModeOf(player);
            g.ScaleMode = mode == Mode.Scale;
            if (g.Active == Handle.None && g.Entity != null)
                g.Position = centerPivot.Contains(player)
                    ? g.Entity.transform.TransformPoint(g.Entity.bounds.center) : g.Entity.transform.position;
            // Resize in the same step as any move, so it's never drawn at the old position's size
            g.Size = SizeAt(player.eyes.position, g.Position);
            g.FrameTurns = mode == Mode.Local && g.HasEntity;
            g.Frame = mode != Mode.World && g.Entity != null
                ? g.Entity.transform.rotation : Quaternion.identity;
        }

        // ---- The tool and its command ----
        // The gizmo only shows and responds while the player holds the tool.

        private const string ToolName = "Tinker Tool";

        [ChatCommand("tinker")]
        void CmdTinker(BasePlayer player, string command, string[] args) {
            if (!Allowed(player)) return;
            switch (args.Length > 0 ? args[0].ToLower() : "") {
                case "": GiveTool(player); break;
                case "mode": NextMode(player); break;
                case "drop": DropSelected(player); break;
                case "rate": ReplyRate(player); break;
                default: Reply(player, "Usage"); break;
            }
        }

        private void GiveTool(BasePlayer player) {
            var item = ItemManager.CreateByName("pipetool");
            if (item == null) { Reply(player, "NoTool"); return; }
            item.name = ToolName;
            item.MarkDirty();
            player.GiveItem(item);
            SendReply(player, string.Format(T(player, "Given"), ToolName));
        }

        private static bool HoldingTool(BasePlayer player) {
            var item = player.GetActiveItem();
            return item != null && item.info.shortname == "pipetool" && item.name == ToolName;
        }

        // Returning non-null cancels the hit, so dragging doesn't also repair what you point at
        private object OnHammerHit(BasePlayer player, HitInfo info) =>
            gizmos.ContainsKey(player) && HoldingTool(player) ? (object)true : null!;

        // Stops the pipe tool connecting or clearing pipes while the gizmo is open
        private object CanUseWire(BasePlayer player) =>
            gizmos.ContainsKey(player) && HoldingTool(player) ? (object)false : null!;

        // Grows with distance so it looks about the same size on screen
        private static float SizeAt(Vector3 eyes, Vector3 position) =>
            Mathf.Clamp(Vector3.Distance(eyes, position) * 0.25f, 0.5f, 5f);

        // ---- Reset: hold right click on a handle ----
        private static float ResetHold => config.ResetSeconds;

        // Position resets to where it was before the gizmo first moved it (forgotten on reload).
        // Rotation resets to world aligned.
        private readonly Dictionary<BaseEntity, Vector3> homes = new Dictionary<BaseEntity, Vector3>();

        private void OnEntityKill(BaseNetworkable entity) {
            if (entity is BaseEntity e && homes.Remove(e) && homes.Count == 0) WatchKills(false);
        }

        private void RememberHome(Gizmo g) {
            if (!g.HasEntity) g.FreeHome ??= g.Position;
            else if (!homes.ContainsKey(g.Entity)) {
                homes[g.Entity] = g.Entity.transform.position;
                WatchKills(true);
            }
        }

        private const float CenterRadius = 0.15f; // aim this close and the middle handle is picked

        private static Handle HandleAt(Gizmo g, Ray ray) {
            if (g.ScaleMode) return PickScale(g, ray);
            // The center sphere wins over anything behind or in front of it
            if (DistanceToRay(ray, g.Position) < CenterRadius * g.Size) return Handle.Free;
            var arc = PickArc(g, ray, out g.Grab);
            return arc != Handle.None ? arc : Pick(g, ray);
        }

        private static bool Lost(Gizmo g) => g.HasEntity && (g.Entity == null || g.Entity.IsDestroyed);

        private bool StartReset(BasePlayer player) {
            if (!gizmos.TryGetValue(player, out var g) || g.Active != Handle.None) return false;
            if (Lost(g)) return false;
            UpdateFrame(player, g);
            var handle = HandleAt(g, AimRay(player));
            if (handle == Handle.None) return false;
            g.Hover = g.Resetting = handle;
            g.ResetAt = Time.realtimeSinceStartup + ResetHold;
            return true;
        }

        // Letting go or aiming off the handle cancels
        private void UpdateReset(BasePlayer player, Gizmo g, InputState input, Ray ray) {
            bool released = !input.IsDown(BUTTON.FIRE_SECONDARY);
            if (released || HandleAt(g, ray) != g.Resetting) {
                if (released && Time.realtimeSinceStartup < g.ResetAt - ResetHold + TapTime) OpenMenu(player, g);
                g.Resetting = Handle.None;
                return;
            }
            if (Time.realtimeSinceStartup < g.ResetAt) return;
            Reset(player, g, g.Resetting);
            g.Resetting = Handle.None;
        }

        private void Reset(BasePlayer player, Gizmo g, Handle h) {
            Vector3 localPivot = g.HasEntity ? g.Entity.transform.InverseTransformPoint(g.Position) : Vector3.zero;
            if (IsScale(h)) {
                Vector3 scale = GetScale(g.Entity);
                Vector3 affected = Mask(h);
                for (int i = 0; i < 3; i++)
                    if (affected[i] > 0f) scale[i] = 1f;
                SetScale(g.Entity, scale);
            } else if (IsRing(h)) {
                if (!g.HasEntity) return;
                // Zero one of pitch (X), heading (Y) or roll (Z). Zeroing X and Z leaves it exactly upright.
                Vector3 angles = g.Entity.transform.rotation.eulerAngles;
                angles[h - Handle.RotateX] = 0f;
                g.Entity.transform.rotation = Quaternion.Euler(angles);
            } else {
                // The center sphere also straightens the whole rotation and restores the size
                if (h == Handle.Free && g.HasEntity) {
                    g.Entity.transform.rotation = Quaternion.identity;
                    if (GetScale(g.Entity) != Vector3.one) SetScale(g.Entity, Vector3.one);
                }

                Vector3? home = g.HasEntity
                    ? homes.TryGetValue(g.Entity, out var saved) ? saved : (Vector3?)null
                    : g.FreeHome;
                if (home != null) {
                    Vector3 offset = (g.HasEntity ? g.Entity.transform.position : g.Position) - home.Value;
                    if (IsAxis(h)) {
                        offset = Vector3.Project(offset, Axis(g, h));
                    } else if (h != Handle.Free) {
                        offset = Vector3.ProjectOnPlane(offset, PlaneNormal(g, h, Vector3.zero));
                    }
                    if (g.HasEntity) g.Entity.transform.position -= offset;
                    else g.Position -= offset;
                } else if (h != Handle.Free) {
                    Reply(player, "NotMoved");
                    return;
                }
            }

            if (!g.HasEntity) return;
            if (IsRing(h) || IsScale(h)) KeepPivot(g, localPivot);
            Commit(g.Entity);
        }

        private const int ProgressSegments = 24;

        // A circle around the aim point that fills clockwise while right click is held
        private void DrawProgress(BasePlayer player, float t, Gizmo g) {
            float progress = Mathf.Clamp01(1f - (g.ResetAt - Time.realtimeSinceStartup) / ResetHold);
            Ray ray = AimRay(player);
            Vector3 center = ray.GetPoint(Vector3.Distance(ray.origin, g.Position));
            Quaternion view = Quaternion.LookRotation(ray.direction);
            float radius = 0.08f * g.Size;

            Vector3 Point(float fraction) {
                float a = fraction * 2f * Mathf.PI;
                return center + view * new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f) * radius;
            }

            int filled = Mathf.CeilToInt(progress * ProgressSegments);
            for (int i = 0; i < filled; i++)
                Line(player, Point((float)i / ProgressSegments), Point((float)(i + 1) / ProgressSegments), Color.white, t);

            Text(player, center + view * Vector3.down * (radius * 1.6f), T(player, "Reset." + g.Resetting), t);
        }

        // Removes shapes that would otherwise linger. Also clears the player's other ddraw shapes.
        private static void Erase(BasePlayer player, Gizmo g) {
            if (!g.LongLived) return;
            DDraw.Clear(player);
            g.LongLived = false;
        }

        private bool RemoveGizmo(BasePlayer player) {
            if (!gizmos.TryGetValue(player, out var g)) return false;
            CloseMenu(player);
            Erase(player, g);
            return gizmos.Remove(player);
        }

        // Where the player is looking from and to. The server only moves the eyes down for a crouch
        // once the player also moves or looks around, so on foot the height comes from the crouch itself.
        private static Ray AimRay(BasePlayer player) {
            var ray = player.eyes.HeadRay();
            if (!player.isMounted && !player.IsCrawling()) {
                Vector3 origin = ray.origin; // keeps any sideways lean
                origin.y = player.transform.position.y + PlayerEyes.EyeOffset.y
                    + PlayerEyes.DuckOffset.y * player.modelState.ducking;
                ray.origin = origin;
            }
            return ray;
        }

        private static BaseEntity LookedAt(BasePlayer player) =>
            Physics.Raycast(AimRay(player), out var hit, config.SelectRange) ? hit.GetEntity() : null!;

        // Right click selects what you're looking at and opens its menu; on nothing it deselects
        private void RightClick(BasePlayer player) {
            if (gizmos.TryGetValue(player, out var g) && g.Active != Handle.None) return;
            Select(player); // keeps the current selection if you're looking at it
            if (gizmos.TryGetValue(player, out var selected) && LookedAt(player) == selected.Entity)
                OpenMenu(player, selected);
        }

        // Left click: select what you're looking at, or deselect if there's nothing to select
        private void Select(BasePlayer player) {
            var target = LookedAt(player);
            if (gizmos.TryGetValue(player, out var old)) {
                if (old.Active != Handle.None) return; // don't switch in the middle of a drag
                if (old.HasEntity && target == old.Entity) return;
                RemoveGizmo(player);
            }
            if (target == null || target is BasePlayer || !CanEdit(player, target)) return;
            gizmos[player] = NewGizmo(player, target);
        }

        private static Gizmo NewGizmo(BasePlayer player, BaseEntity entity) => new Gizmo {
            Entity = entity, Position = entity.transform.position,
            Size = SizeAt(player.eyes.position, entity.transform.position)
        };

        private void OnPlayerInput(BasePlayer player, InputState input) {
            if (input.WasJustPressed(BUTTON.FIRE_SECONDARY) && HoldingTool(player) && CanUse(player)) {
                // On a handle it starts a reset (or a tap opens the menu)
                if (!StartReset(player)) RightClick(player);
                return;
            }
            if (!gizmos.TryGetValue(player, out var g)) {
                if (input.WasJustPressed(BUTTON.FIRE_PRIMARY) && HoldingTool(player) && CanUse(player)) Select(player);
                return;
            }
            if (!CanUse(player)) { RemoveGizmo(player); return; } // permission revoked
            if (Lost(g)) { RemoveGizmo(player); return; }

            if (!HoldingTool(player)) {
                // Switching away from the tool forgets the selection
                if (g.Active != Handle.None && g.Changed) Refresh(g.Entity);
                RemoveGizmo(player);
                return;
            }

            Ray ray = AimRay(player);

            if (g.Resetting != Handle.None) {
                UpdateReset(player, g, input, ray);
                return;
            }

            g.Size = SizeAt(ray.origin, g.Position);

            if (g.Active == Handle.None) {
                if (input.WasJustPressed(BUTTON.RELOAD)) {
                    NextMode(player);
                }
                UpdateFrame(player, g);
                g.Hover = HandleAt(g, ray);
                if (!input.WasJustPressed(BUTTON.FIRE_PRIMARY)) return;
                if (g.Hover == Handle.None) {
                    // Away from the handles, left click selects another object, or deselects on nothing.
                    // Clicking the selected object itself does nothing.
                    Select(player);
                    return;
                }

                BeginDrag(player, g, ray);
                return;
            }

            if (!input.IsDown(BUTTON.FIRE_PRIMARY)) {
                g.Active = Handle.None;
                if (g.Changed) Refresh(g.Entity);
                return;
            }

            g.Snap = input.IsDown(BUTTON.SPRINT);
            g.Gain = input.IsDown(BUTTON.DUCK) ? FineGain : 1f;
            // Ctrl also crouches. Aim with the real eyes, but don't let the change of height itself
            // drag anything: "before" is this tick's aim from last tick's height.
            float feet = player.transform.position.y;
            Ray before = new Ray(new Vector3(ray.origin.x, feet + g.EyeHeight, ray.origin.z), ray.direction);
            g.EyeHeight = ray.origin.y - feet;

            if (IsRing(g.Active)) Rotate(g, ray, before);
            else if (IsScale(g.Active)) Scale(g, ray, before);
            else if (g.Active == Handle.Free && g.HasEntity && Snapping(player)) SnapToSurface(g, ray);
            else Move(g, ray, before);
        }

        // Starts dragging the hovered handle, unless the aim gives nothing to drag along
        private void BeginDrag(BasePlayer player, Gizmo g, Ray ray) {
            g.StartPosition = g.Position;
            g.Changed = false;
            g.RawMove = g.Move = Vector3.zero;
            g.RawAngle = g.Turn = g.RawOffset = g.Offset = 0f;
            if (g.HasEntity) g.StartRotation = g.Entity.transform.rotation;
            g.EyeHeight = ray.origin.y - player.transform.position.y;
            g.Aim = ray.direction;
            if (g.HasEntity) {
                g.PivotOffset = g.Position - g.Entity.transform.position;
                g.LocalPivot = g.Entity.transform.InverseTransformPoint(g.Position);
            }
            RememberHome(g);

            if (IsRing(g.Hover)) {
                g.StartRotation = g.HasEntity ? g.Entity.transform.rotation : Quaternion.identity;
                g.TurnAxis = Axis(g, g.Hover);
                g.TurnSize = g.Size;
                g.Tangent = Vector3.Cross(g.TurnAxis, g.Grab - g.Position).normalized;
                g.ByAngle = RingArm(g, ray, out g.StartArm);
                if (!g.ByAngle) {
                    if (!ClosestOnAxis(g.Grab, g.Tangent, ray, out float grabbed)) return;
                    g.StartHit = g.Tangent * grabbed;
                }
                g.Angle = 0f;
                // Taken before Active is set, so it isn't turned by the drag
                g.FanStart = (ArcPoint(g, g.Hover, 1f, ArcStart + ArcSweep * 0.5f) - g.Position).normalized;
                g.Active = g.Hover;
            } else if (IsScale(g.Hover)) {
                StartScaling(player, g, ray);
            } else {
                g.DragNormal = PlaneNormal(g, g.Hover, ray.direction);
                g.GrabDistance = Vector3.Distance(ray.origin, g.Position);
                if (DragPoint(g.Hover, g, ray, out g.StartHit)) g.Active = g.Hover;
            }
        }

        private void Move(Gizmo g, Ray ray, Ray before) {
            if (!DragPoint(g.Active, g, ray, out var point)) return;
            Vector3 raw = point - g.StartHit;
            Vector3 aimed = DragPoint(g.Active, g, before, out var earlier) ? earlier - g.StartHit : raw;
            g.Move += (aimed - g.RawMove) * g.Gain;
            g.RawMove = raw;
            Vector3 delta = g.Move;
            if (g.Snap) {
                // Snap the distance moved, along the gizmo's own axes
                Vector3 local = Quaternion.Inverse(g.Frame) * delta;
                delta = g.Frame * new Vector3(SnapTo(local.x, MoveSnap * g.Gain), SnapTo(local.y, MoveSnap * g.Gain), SnapTo(local.z, MoveSnap * g.Gain));
            }
            Vector3 target = g.StartPosition + delta;
            if ((target - g.Position).sqrMagnitude < 0.0001f) return;
            g.Position = target;

            if (g.HasEntity) {
                g.Entity.transform.position = target - g.PivotOffset;
                g.Entity.SendNetworkUpdateImmediate();
                g.Changed = true;
            }
        }

        // Reused for every ray, as surface snap casts one on each input tick
        private readonly RaycastHit[] hits = new RaycastHit[64];

        // Puts the object where you aim, its base against the surface, keeping its heading
        private void SnapToSurface(Gizmo g, Ray ray) {
            var ent = g.Entity;
            float nearest = float.MaxValue;
            Vector3 point = Vector3.zero, normal = Vector3.up;
            int count = Physics.RaycastNonAlloc(ray, hits, config.SurfaceRange, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++) {
                var hit = hits[i];
                if (hit.distance >= nearest || IsPartOf(ent, hit)) continue;
                nearest = hit.distance;
                point = hit.point;
                normal = hit.normal;
            }
            if (nearest == float.MaxValue) return; // aiming at the sky: stay put

            Quaternion rotation = Quaternion.FromToRotation(g.StartRotation * Vector3.up, normal) * g.StartRotation;
            // Objects whose origin isn't at their base are raised so they don't sink in
            float lift = Mathf.Max(0f, -ent.bounds.min.y * ent.transform.lossyScale.y);
            Vector3 position = point + normal * lift;
            if ((position - ent.transform.position).sqrMagnitude < 0.0001f && Quaternion.Angle(rotation, ent.transform.rotation) < 0.5f) return;

            ent.transform.SetPositionAndRotation(position, rotation);
            g.Position = ent.transform.TransformPoint(g.LocalPivot);
            ent.SendNetworkUpdateImmediate();
            g.Changed = true;
        }

        // 1 for each axis the handle moves, turns around or scales
        private static Vector3 Mask(Handle h) {
            switch (h) {
                case Handle.X: case Handle.RotateX: case Handle.ScaleX: return Vector3.right;
                case Handle.Y: case Handle.RotateY: case Handle.ScaleY: return Vector3.up;
                case Handle.Z: case Handle.RotateZ: case Handle.ScaleZ: return Vector3.forward;
                case Handle.XY: case Handle.ScaleXY: return new Vector3(1f, 1f, 0f);
                case Handle.XZ: case Handle.ScaleXZ: return new Vector3(1f, 0f, 1f);
                case Handle.YZ: case Handle.ScaleYZ: return new Vector3(0f, 1f, 1f);
                default: return Vector3.one;
            }
        }

        // Which way a single-axis handle points
        private static Vector3 Axis(Gizmo g, Handle h) => g.Frame * Mask(h);

        // Red, green, blue for X, Y, Z. A plane takes the color of the axis it doesn't use.
        private static Color ColorOf(Handle h) {
            Vector3 mask = Mask(h);
            if (mask == Vector3.one) return Color.white;
            bool plane = mask.x + mask.y + mask.z > 1f;
            for (int i = 0; i < 2; i++)
                if (mask[i] > 0f != plane) return i == 0 ? Color.red : Color.green;
            return Color.blue;
        }

        private static bool IsAxis(Handle h) => h >= Handle.X && h <= Handle.Z;

        private static bool IsRing(Handle h) => h >= Handle.RotateX && h <= Handle.RotateZ;

        // Rotation handles: 45 degree curved arrows in the angle between two axis arrows
        private const float ArcInner = 0.7f, ArcOuter = 0.85f, ArcStart = 22.5f, ArcSweep = 45f;
        private const int ArcSegments = 6;
        private const float ArrowHead = 0.1f;

        private static Vector3 ArcPoint(Gizmo g, Handle h, float radius, float degrees) {
            PlaneAxes(g, h == Handle.RotateX ? Handle.YZ : h == Handle.RotateY ? Handle.XZ : Handle.XY, out var a, out var b);
            float r = degrees * Mathf.Deg2Rad;
            Vector3 offset = (a * Mathf.Cos(r) + b * Mathf.Sin(r)) * (radius * g.Size);
            // The dragged arrow turns with the drag and snaps back on release
            if (g.Active == h && !g.FrameTurns) offset = Quaternion.AngleAxis(g.Angle, g.TurnAxis) * offset;
            return g.Position + offset;
        }

        // The arc passing closest to the aim ray, and the point on it
        private static Handle PickArc(Gizmo g, Ray ray, out Vector3 grab) {
            grab = g.Position;
            Handle best = Handle.None;
            float bestDistance = 0.08f * g.Size;
            for (var h = Handle.RotateX; h <= Handle.RotateZ; h++) {
                for (int i = 0; i <= ArcSegments * 2; i++) {
                    float degrees = ArcStart + ArcSweep * i / (ArcSegments * 2);
                    Vector3 outward = ArcPoint(g, h, 1f, degrees) - g.Position;
                    for (int ring = 0; ring <= 2; ring++) {
                        Vector3 point = g.Position + outward * Mathf.Lerp(ArcInner, ArcOuter, ring * 0.5f);
                        float d = DistanceToRay(ray, point);
                        if (d < bestDistance) { best = h; bestDistance = d; grab = point; }
                    }
                }
            }
            return best;
        }

        private const float EdgeOn = 0.2f;    // flatter views than this make the ring's plane unusable
        private const float ArmMinimum = 0.2f; // of the gizmo's size: nearer the middle, the angle jumps about

        // Where the aim crosses the plane of the ring being turned, seen from its middle
        private static bool RingArm(Gizmo g, Ray ray, out Vector3 arm) {
            arm = Vector3.zero;
            float facing = Vector3.Dot(ray.direction, g.TurnAxis);
            if (Mathf.Abs(facing) < EdgeOn) return false;
            float distance = Vector3.Dot(g.Position - ray.origin, g.TurnAxis) / facing;
            if (distance <= 0f) return false;
            arm = ray.GetPoint(distance) - g.Position;
            return arm.magnitude > ArmMinimum * g.TurnSize;
        }

        // How far round the aim has gone since the drag began, in degrees
        private static bool TurnOf(Gizmo g, Ray ray, out float degrees) {
            degrees = 0f;
            if (g.ByAngle) {
                if (!RingArm(g, ray, out var arm)) return false;
                // Counted on from the last angle, so it can go past half a turn and keep going
                degrees = g.RawAngle + Mathf.DeltaAngle(g.RawAngle, Vector3.SignedAngle(g.StartArm, arm, g.TurnAxis));
                return true;
            }
            // Seen edge-on: slide along the ring's tangent, one radius of travel being one radian
            if (!ClosestOnAxis(g.Grab, g.Tangent, ray, out float along)) return false;
            degrees = (along - Vector3.Dot(g.StartHit, g.Tangent)) / g.TurnSize * Mathf.Rad2Deg;
            return true;
        }

        // The ring turns by as far as the aim travels around it
        private void Rotate(Gizmo g, Ray ray, Ray before) {
            if (!TurnOf(g, ray, out float raw)) return;
            float aimed = TurnOf(g, before, out float earlier) ? earlier : raw;
            g.Turn += (aimed - g.RawAngle) * g.Gain;
            g.RawAngle = raw;
            float angle = g.Snap ? SnapTo(g.Turn, AngleSnap * g.Gain) : g.Turn;
            if (Mathf.Abs(angle - g.Angle) < 0.5f) return;
            g.Angle = angle;

            if (g.HasEntity) {
                g.Entity.transform.rotation = Quaternion.AngleAxis(angle, g.TurnAxis) * g.StartRotation;
                KeepPivot(g, g.LocalPivot);
                g.Entity.SendNetworkUpdateImmediate();
                g.Changed = true;
            }
        }

        private static void DrawArc(BasePlayer player, float t, Color c, Gizmo g, Handle h) {
            const float radius = (ArcInner + ArcOuter) * 0.5f, end = ArcStart + ArcSweep;
            for (int i = 0; i < ArcSegments; i++)
                Line(player, ArcPoint(g, h, radius, ArcStart + ArcSweep * i / ArcSegments),
                     ArcPoint(g, h, radius, ArcStart + ArcSweep * (i + 1) / ArcSegments), c, t);

            // A 90 degree head at each end: barbs 45 degrees either side of the curve
            void Head(float degrees, float inward) {
                Vector3 tip = ArcPoint(g, h, radius, degrees);
                Vector3 back = (ArcPoint(g, h, radius, degrees + inward) - tip).normalized;
                Vector3 side = (tip - g.Position).normalized;
                Line(player, tip, tip + (back + side).normalized * (ArrowHead * g.Size), c, t);
                Line(player, tip, tip + (back - side).normalized * (ArrowHead * g.Size), c, t);
            }
            Head(ArcStart, 1f);
            Head(end, -1f);
        }

        // ---- Scaling, done by Entity Scale Manager ----
        [PluginReference] private Plugin EntityScaleManager = null!;

        private static float MinScale => config.MinScale;
        private static float MaxScale => config.MaxScale;
        private const float SmallScale = 0.25f;                 // below this, growing is sped up

        private static bool IsScale(Handle h) => h >= Handle.ScaleX && h <= Handle.ScaleYZ;

        private Vector3 GetScale(BaseEntity ent) =>
            EntityScaleManager?.Call("API_GetScale", ent) is Vector3 scale ? scale : Vector3.one;

        private bool SetScale(BaseEntity ent, Vector3 scale) =>
            EntityScaleManager?.Call("API_ScaleEntity", ent, scale) is true;

        // While dragged a handle follows the aim, and snaps back on release.
        // Uniform scaling stretches all three together.
        private static Vector3 CubePosition(Gizmo g, Handle h) {
            float length = g.Size;
            if (IsScale(g.Active) && Mask(g.Active)[h - Handle.ScaleX] > 0f) length += g.Offset;
            return g.Position + Axis(g, h) * Mathf.Max(length, 0.15f * g.Size);
        }

        // How far a dragged plane square has grown
        private static float Stretch(Gizmo g) => Mathf.Max(1f + g.Offset / g.Size, 0.15f);

        private static bool IsScalePlane(Handle h) => h >= Handle.ScaleXY && h <= Handle.ScaleYZ;

        // The move plane in the same position: ScaleXY is drawn where XY is, and so on
        private static Handle PlaneOf(Handle h) => Handle.XY + (h - Handle.ScaleXY);

        private static Handle PickScale(Gizmo g, Ray ray) {
            if (!g.HasEntity) return Handle.None;
            if (DistanceToRay(ray, g.Position) < CenterRadius * g.Size) return Handle.ScaleAll;
            var plane = PickPlane(g, ray, Handle.ScaleXY);
            return plane != Handle.None ? plane : PickAxis(g, ray, Handle.ScaleX);
        }

        private static Vector3 UpperRight(Ray ray) =>
            Quaternion.LookRotation(ray.direction) * new Vector3(1f, 1f, 0f).normalized;

        private void StartScaling(BasePlayer player, Gizmo g, Ray ray) {
            if (EntityScaleManager == null) { Reply(player, "NoScaleManager"); return; }
            bool uniform = g.Hover == Handle.ScaleAll;
            // The center cube has no axis of its own: drag towards the upper right to grow
            if (uniform) {
                g.ScaleDirection = UpperRight(ray);
            } else if (IsScalePlane(g.Hover)) {
                // A plane is dragged along its diagonal
                PlaneAxes(g, PlaneOf(g.Hover), out var a, out var b);
                g.ScaleDirection = (a + b).normalized;
            } else {
                g.ScaleDirection = Axis(g, g.Hover);
            }
            if (!ClosestOnAxis(g.Position, g.ScaleDirection, ray, out g.GrabDistance)) return;
            if (!uniform && g.GrabDistance < 0.1f) return;
            g.StartScale = g.CurrentScale = GetScale(g.Entity);
            g.Active = g.Hover;
        }

        // Axis: dragging twice as far from the center doubles it. Center: one gizmo length adds 100%.
        private void Scale(Gizmo g, Ray ray, Ray before) {
            bool uniform = g.Active == Handle.ScaleAll;
            float raw, aimed;
            if (uniform) {
                // Only turning the aim counts, so walking around the object doesn't change its size
                g.ScaleDirection = UpperRight(ray);
                raw = g.RawOffset + Vector3.Dot(ray.direction - g.Aim, g.ScaleDirection)
                    * Vector3.Distance(ray.origin, g.Position);
                g.Aim = ray.direction;
                aimed = raw; // follows the aim's direction, which height doesn't change
            } else {
                if (!ClosestOnAxis(g.Position, g.ScaleDirection, ray, out float t)) return;
                raw = t - g.GrabDistance;
                aimed = ClosestOnAxis(g.Position, g.ScaleDirection, before, out float earlier) ? earlier - g.GrabDistance : raw;
            }
            g.Offset += (aimed - g.RawOffset) * g.Gain;
            g.RawOffset = raw;
            float factor = 1f + g.Offset / (uniform ? g.Size : g.GrabDistance);
            factor = Mathf.Max(factor, 0f);
            // Limit the factor, not each axis, so the affected axes keep their proportions
            Vector3 scale = g.StartScale, affected = Mask(g.Active);
            // A tiny object would take many drags to grow by ratio alone
            float largest = 0f;
            for (int i = 0; i < 3; i++)
                if (affected[i] > 0f) largest = Mathf.Max(largest, scale[i]);
            if (factor > 1f && largest < SmallScale) factor = 1f + (factor - 1f) * SmallScale / Mathf.Max(largest, MinScale);
            if (g.Snap) {
                bool single = g.Active >= Handle.ScaleX && g.Active <= Handle.ScaleZ; // one axis: snap its value
                int axis = g.Active - Handle.ScaleX;
                factor = single
                    ? Mathf.Max(SnapTo(scale[axis] * factor, ScaleSnap * g.Gain), ScaleSnap * g.Gain) / scale[axis]
                    : Mathf.Max(SnapTo(factor, ScaleSnap * g.Gain), ScaleSnap * g.Gain);
            }
            for (int i = 0; i < 3; i++)
                if (affected[i] > 0f) factor = Mathf.Clamp(factor, MinScale / scale[i], MaxScale / scale[i]);
            for (int i = 0; i < 3; i++)
                if (affected[i] > 0f) scale[i] *= factor;

            if ((scale - g.CurrentScale).magnitude < Mathf.Min(0.01f, g.CurrentScale.magnitude * 0.02f) || !SetScale(g.Entity, scale)) return;
            KeepPivot(g, g.LocalPivot);
            g.Entity.SendNetworkUpdateImmediate();
            g.CurrentScale = scale;
            g.Changed = true;
        }

        private static void DrawScaleHandles(BasePlayer player, float t, Gizmo g, Handle lit) {
            if (!g.HasEntity) return;
            Vector3 rotation = g.Frame.eulerAngles;
            for (var h = Handle.ScaleX; h <= Handle.ScaleZ; h++) {
                Color c = h == lit ? Color.yellow : ColorOf(h);
                if (!Shows(g, h)) continue;
                Vector3 end = CubePosition(g, h);
                // From the face of the center cube (if it's shown) to the face of the end cube
                Vector3 along = Axis(g, h);
                Vector3 start = g.Position + along * (Shows(g, Handle.ScaleAll) ? 0.075f * g.Size : 0f);
                Line(player, start, end - along * (0.05f * g.Size), c, t);
                DDraw.Box(player, end, Vector3.one * (0.1f * g.Size), rotation, c, t, distanceFade: false, zTest: false);
            }
            for (var h = Handle.ScaleXY; h <= Handle.ScaleYZ; h++) {
                Color c = h == lit ? Color.yellow : ColorOf(h);
                if (!Shows(g, h)) continue;
                bool dragged = g.Active == h || g.Active == Handle.ScaleAll;
                float stretch = dragged ? Stretch(g) : 1f;
                DrawSquare(player, t, c, g, PlaneOf(h), stretch);
            }
            if (!Shows(g, Handle.ScaleAll)) return;
            float center = 0.15f * g.Size;
            DDraw.Box(player, g.Position, Vector3.one * center, rotation,
                lit == Handle.ScaleAll ? Color.yellow : ColorOf(Handle.ScaleAll), t, distanceFade: false, zTest: false);
        }

        // CAD-style readout: a small fan from the center, sweeping from the middle of the grabbed arrow
        private static void DrawAngle(BasePlayer player, float t, Gizmo g) {
            Color colour = Color.Lerp(ColorOf(g.Active), Color.black, 0.4f);
            Vector3 start = g.FanStart * (0.5f * g.Size); // inside the handles
            float sweep = Mathf.Clamp(g.Angle, -360f, 360f); // the label still counts past a full turn

            Vector3 Point(float degrees) => g.Position + Quaternion.AngleAxis(degrees, g.TurnAxis) * start;

            // A short tick every 10 degrees, counted from the start.
            // They stay put as the angle changes; the last piece is whatever is left over.
            int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(sweep) / 10f));
            float step = Mathf.Sign(sweep) * 10f;
            for (int i = 0; i < steps; i++) {
                Vector3 from = Point(step * i), to = Point(i == steps - 1 ? sweep : step * (i + 1));
                Line(player, from, to, colour, t);
                if (i > 0) Line(player, Vector3.Lerp(g.Position, from, 0.85f), from, colour, t);
            }
            Line(player, g.Position, Point(0f), Color.gray, t);
            Line(player, g.Position, Point(sweep), Color.gray, t);

            // Label halfway round the fan, just outside it
            Vector3 label = g.Position + (Point(sweep * 0.5f) - g.Position) * 1.25f;
            Text(player, label, $"{g.Angle:F1}°", t, 0.8f);
        }

        // While dragging, only the handle in use is drawn. Uniform scale keeps them all, as they stretch.
        private static bool Shows(Gizmo g, Handle h) =>
            g.Active == Handle.None || g.Active == h || (g.Active == Handle.ScaleAll && IsScale(h));

        // "1.20 m, -0.40 m" for the axes in use only; scale is "1.50x"
        private static string Values(Vector3 value, Vector3 axes, string unit) {
            string suffix = unit == "x" ? unit : " " + unit;
            var parts = new List<string>();
            for (int i = 0; i < 3; i++)
                if (axes[i] > 0f) parts.Add(value[i].ToString(unit == "x" && value[i] < 0.1f ? "F3" : "F2") + suffix);
            return string.Join(", ", parts);
        }

        // Just past the handle being dragged
        private static Vector3 MoveLabelPosition(Gizmo g) {
            Handle h = g.Active;
            Vector3 lift = Vector3.up * (g.Size * 0.25f); // keeps the text clear of the shapes
            if (IsAxis(h)) return g.Position + Axis(g, h) * (g.Size * 1.15f) + lift;
            if (h == Handle.Free) return g.Position + lift * 1.6f;
            PlaneAxes(g, h, out var a, out var b);
            return g.Position + (a + b) * (g.Size * 0.55f) + lift;
        }

        // Travels with the dragged cube or plane. The center cube stays put, so there it follows the aim.
        private static Vector3 ScaleLabelPosition(Gizmo g) {
            Handle h = g.Active;
            Vector3 lift = Vector3.up * (g.Size * 0.25f);
            if (h == Handle.ScaleAll) return g.Position + g.ScaleDirection * (g.GrabDistance + g.Offset) + lift;
            if (!IsScalePlane(h)) return CubePosition(g, h) + lift;
            PlaneAxes(g, PlaneOf(h), out var a, out var b);
            return g.Position + (a + b) * (g.Size * 0.55f * Stretch(g)) + lift;
        }

        private static float FineGain => config.FineGain; // ctrl: movement and snap steps are this much smaller
        // Snap steps while shift is held: metres, degrees and scale
        private static float MoveSnap => config.MoveSnap;
        private static float AngleSnap => config.AngleSnap;
        private static float ScaleSnap => config.ScaleSnap;

        private static float SnapTo(float value, float step) => Mathf.Round(value / step) * step;

        // ---- HUD: hints for whatever you can do right now ----
        private const string HudName = "tinker.hud";
        // What each player currently sees, so the UI is only re-sent when it changes
        private readonly Dictionary<BasePlayer, (bool, bool, string, ulong, Mode, bool, bool, bool)> huds =
            new Dictionary<BasePlayer, (bool, bool, string, ulong, Mode, bool, bool, bool)>();

        private void UpdateHuds() {
            bool inUse = gizmos.Count > 0;
            foreach (var player in BasePlayer.activePlayerList) {
                if (!HoldingTool(player) || !CanUse(player)) { HideHud(player); continue; }
                inUse = true;
                // Everything HudRows depends on
                bool open = gizmos.TryGetValue(player, out var g);
                var key = (open, open && g.HasEntity, open && g.Entity != null ? g.Entity.ShortPrefabName : "",
                    open && g.Entity != null ? g.Entity.skinID : 0UL,
                    ModeOf(player), centerPivot.Contains(player),
                    open && g.Active != Handle.None, open && g.Resetting != Handle.None);
                if (huds.TryGetValue(player, out var shown) && shown.Equals(key)) continue;
                huds[player] = key;
                ShowHud(player, HudRows(player));
            }
            Listen(inUse);
        }

        // A row is either status (name and value) or a control (key and what it does). A null name is a divider.
        private List<(string Name, string Value, bool IsKey)> HudRows(BasePlayer player) {
            var mode = ModeOf(player);
            bool open = gizmos.TryGetValue(player, out var g);
            var rows = new List<(string Name, string Value, bool IsKey)>();
            void Status(string name, string value) => rows.Add((T(player, name), T(player, value), false));
            void Key(string key, string action) => rows.Add((T(player, key), T(player, action), true));

            if (!open || g.Entity == null) Status("Selected", !open ? "Nothing" : "FreePoint"); // else pictured above
            // Mode and pivot only mean something once there is something selected
            if (open) Status("Mode", mode.ToString());
            if (open && g.HasEntity) Status("Pivot", centerPivot.Contains(player) ? "Center" : "Origin");
            rows.Add((null!, "", false));

            // Only what can be done right now
            if (!open) {
                Key("Click", "SelectObject");
            } else if (g.Active != Handle.None) {
                Key("Release", "Finish");
                Key("Shift", "Snap");
                Key("Ctrl", "FineAdjust");
            } else if (g.Resetting != Handle.None) {
                Key("Hold", "Reset");
                Key("Release", "Cancel");
            } else {
                if (mode != Mode.Scale) Key("LeftDrag", "MoveRotate");
                else if (g.HasEntity) Key("LeftDrag", "Scale");
                Key("RightClick", "Menu");
                Key("RightHold", "ResetHandle");
                Key("ReloadKey", "NextMode");
                Key("Shift", "Snap");
                Key("Ctrl", "FineAdjust");
                Key("ClickAway", "Deselect");
            }
            return rows;
        }

        private void ShowHud(BasePlayer player, List<(string Name, string Value, bool IsKey)> rows) {
            const int width = 250, rowHeight = 22, dividerHeight = 13, titleHeight = 34, split = 108;
            CuiHelper.DestroyUi(player, HudName);
            var ui = new CuiElementContainer();

            var selected = gizmos.TryGetValue(player, out var g) ? g.Entity : null;
            int height = titleHeight + 8 + (selected != null ? ItemTitleSize + 4 : 0);
            foreach (var row in rows) height += row.Name == null ? dividerHeight : rowHeight;

            // Top left corner
            ui.Add(new CuiPanel {
                Image = { Color = "0.05 0.05 0.05 0.95" },
                RectTransform = { AnchorMin = "0 1", AnchorMax = "0 1",
                    OffsetMin = $"12 {-12 - height}", OffsetMax = $"{12 + width} -12" }
            }, "Hud", HudName);

            void Box(int left, int top, int right, int boxHeight, string colour) {
                var panel = new CuiPanel { Image = { Color = colour } };
                Place(panel.RectTransform, left, top, right, boxHeight);
                ui.Add(panel, HudName);
            }

            void Text(string text, int left, int top, int right, string colour, int size = 13,
                      TextAnchor align = TextAnchor.MiddleLeft, bool bold = false) {
                var label = new CuiLabel {
                    Text = { Text = text, FontSize = size, Align = align, Color = colour,
                        Font = bold ? "robotocondensed-bold.ttf" : "robotocondensed-regular.ttf" }
                };
                Place(label.RectTransform, left, top, right, rowHeight);
                ui.Add(label, HudName);
            }

            Box(0, 0, 4, height, "0.80 0.55 0.10 1"); // accent stripe down the side
            Text(T(player, "Title"), 14, 8, width - 10, "1 1 1 1", 15, bold: true);

            int y = titleHeight;
            if (selected != null) {
                AddItemTitle(ui, HudName, selected, 14, y, width - 8, ItemTitleSize, 15);
                y += ItemTitleSize + 4;
            }
            foreach (var row in rows) {
                if (row.Name == null) {
                    Box(14, y + dividerHeight / 2, width - 10, 1, "1 1 1 0.2");
                    y += dividerHeight;
                    continue;
                }
                if (row.IsKey) {
                    Box(14, y + 2, split - 10, rowHeight - 4, "1 1 1 0.13");
                    Text(row.Name, 14, y, split - 10, "1 1 1 1", 12, TextAnchor.MiddleCenter, true);
                    Text(row.Value, split, y, width - 8, "0.85 0.85 0.85 1");
                } else {
                    Text(row.Name, 14, y, split - 4, "0.6 0.6 0.6 1");
                    Text(row.Value, split, y, width - 8, "1 1 1 1", bold: true);
                }
                y += rowHeight;
            }
            CuiHelper.AddUi(player, ui);
        }

        private void HideHud(BasePlayer player) {
            CloseMenu(player); // death or a forced item switch mustn't leave the cursor stuck
            if (huds.Remove(player)) CuiHelper.DestroyUi(player, HudName);
        }

        private void Unload() {
            foreach (var player in BasePlayer.activePlayerList) HideHud(player);
            foreach (var player in new List<BasePlayer>(openMenus)) CloseMenu(player);
            // An unfinished drag still has to reach everyone's game
            foreach (var g in gizmos.Values)
                if (g.Active != Handle.None && g.Changed && g.Entity != null) Refresh(g.Entity);
            foreach (var id in iconIds.Values)
                FileStorage.server.Remove(CommunityEntity.ServerInstance.net.ID, uint.Parse(id));
            config = null!;
        }

        // ---- Clickable menu: tap right click on the gizmo ----
        private const string MenuName = "tinker.menu";
        private const string MenuCommand = "tinkertool.menu";
        private const float TapTime = 0.35f;
        private readonly HashSet<BasePlayer> openMenus = new HashSet<BasePlayer>();

        private const int MenuWidth = 270, MenuPad = 8, MenuGap = 6;
        private const string ButtonColour = "0.22 0.22 0.22 1", SelectedColour = "0.80 0.55 0.10 1";

        private void OpenMenu(BasePlayer player, Gizmo g, bool confirmDelete = false) {
            CloseMenu(player);
            var mode = ModeOf(player);
            bool center = centerPivot.Contains(player);

            // The box is filled from the top down; its height is known once everything is in
            var ui = new CuiElementContainer();
            var box = MenuName + ".box";
            int y = MenuPad, buttonCount = 0;
            bool disabled = false; // greys out the buttons added while set, and they do nothing

            // A full-screen layer: it frees the cursor, and clicking outside the menu closes it
            ui.Add(new CuiPanel {
                CursorEnabled = true,
                Image = { Color = "0 0 0 0.25", Material = config.BlurMaterial },
                RectTransform = { AnchorMin = "0 0", AnchorMax = "1 1" }
            }, "Overlay", MenuName);
            ui.Add(new CuiButton {
                Button = { Command = $"{MenuCommand} close", Color = "0 0 0 0" },
                RectTransform = { AnchorMin = "0 0", AnchorMax = "1 1" },
                Text = { Text = "" }
            }, MenuName);
            var background = new CuiPanel {
                Image = { Color = "0.07 0.07 0.07 0.98" },
                RectTransform = { AnchorMin = "0.5 0.5", AnchorMax = "0.5 0.5" }
            };
            ui.Add(background, MenuName, box);

            void Heading(string text) {
                var heading = new CuiLabel {
                    Text = { Text = T(player, text), FontSize = 12, Font = "robotocondensed-bold.ttf",
                        Align = TextAnchor.LowerLeft, Color = "0.75 0.75 0.75 1" }
                };
                Place(heading.RectTransform, MenuPad + 2, y, MenuWidth - MenuPad, 18);
                ui.Add(heading, box);
                y += 20;
            }

            // A button with an icon: above the label in a tile, to its left in a wide button
            void Button(int left, int width, int height, string icon, string label, string action, string colour, bool wide) {
                string name = $"{MenuName}.b{buttonCount++}";
                // Scale buttons without the scale plugin look disabled, but say why when clicked
                bool unavailable = !CanScale && (action == "Scale" || action == "scale" || action == "pastescale");
                bool off = disabled || unavailable;
                var button = new CuiButton {
                    Button = { Command = unavailable ? $"{MenuCommand} noscale" : off ? "" : $"{MenuCommand} {action}", Color = off ? "0.14 0.14 0.14 1" : colour },
                    Text = { Text = "" }
                };
                Place(button.RectTransform, left, y, left + width, height);
                ui.Add(button, box, name);

                const int size = 24;
                int iconX = wide ? width / 2 - 70 : (width - size) / 2;
                int iconY = wide ? (height - size) / 2 : 7;
                if (iconIds.TryGetValue(icon, out var png))
                    ui.Add(new CuiElement {
                        Parent = name,
                        Components = { new CuiRawImageComponent { Png = png, Color = off ? "1 1 1 0.25" : "1 1 1 1" }, Area(iconX, iconY, iconX + size, size) }
                    });
                var caption = new CuiLabel {
                    Text = { Text = T(player, label), FontSize = 15, Font = "robotocondensed-bold.ttf",
                        Align = TextAnchor.MiddleCenter, Color = off ? "1 1 1 0.25" : "1 1 1 1" }
                };
                if (wide) Place(caption.RectTransform, 0, 0, width, height);
                else Place(caption.RectTransform, 0, height - 24, width, 20);
                ui.Add(caption, name);
            }

            // Equal tiles across the menu, then move down past them
            void Row(params (string Icon, string Label, string Action, bool Selected)[] tiles) {
                int width = (MenuWidth - 2 * MenuPad - (tiles.Length - 1) * MenuGap) / tiles.Length;
                for (int i = 0; i < tiles.Length; i++)
                    Button(MenuPad + i * (width + MenuGap), width, 58, tiles[i].Icon, tiles[i].Label, tiles[i].Action,
                        tiles[i].Selected ? SelectedColour : ButtonColour, false);
                y += 58 + MenuGap;
            }

            void Wide(string icon, string label, string action, string colour) {
                Button(MenuPad, MenuWidth - 2 * MenuPad, 36, icon, label, action, colour, true);
                y += 36 + MenuGap;
            }

            if (g.Entity != null) {
                AddItemTitle(ui, box, g.Entity, MenuPad, y, MenuWidth - MenuPad, ItemTitleSize, 18);
                y += ItemTitleSize + MenuGap;
            }
            Heading("HeadingMode");
            Row(("world", "World", "World", mode == Mode.World), ("local", "Local", "Local", mode == Mode.Local),
                ("scale", "Scale", "Scale", mode == Mode.Scale));
            if (g.HasEntity) {
                Heading("HeadingPivot");
                Row(("origin", "Origin", "origin", !center), ("center", "Center", "center", center));
                Heading("HeadingActions");
                Wide("drop", "Drop", "drop", ButtonColour);
                if (Has(player, DuplicatePermission))
                    Row(("copy", "Copy", "copy", false), ("duplicate", "Duplicate", "duplicate", false));
                else Wide("copy", "CopySettings", "copy", ButtonColour);
                bool snapping = Snapping(player);
                var snap = ("surface", snapping ? "SnapOn" : "SnapOff", "surface", snapping);
                if (Has(player, DeletePermission))
                    Row(snap, ("delete", confirmDelete ? "ConfirmDelete" : "Delete",
                        confirmDelete ? "deleteconfirm" : "delete", confirmDelete));
                else Row(snap);
                Heading("HeadingPaste");
                disabled = !clipboard.ContainsKey(player);
                Row(("rotation", "Rotation", "pasterotation", false), ("resize", "Scale", "pastescale", false),
                    ("height", "Height", "pasteheight", false));
                disabled = false;
                Heading("HeadingReset");
                Row(("position", "Position", "position", false), ("rotation", "Rotation", "rotation", false),
                    ("resize", "Scale", "scale", false));
            }
            y += 4;
            Wide("close", "Close", "close", "0.45 0.16 0.12 1");
            int total = y + MenuPad - MenuGap;
            background.RectTransform.OffsetMin = $"40 {-total / 2}";
            background.RectTransform.OffsetMax = $"{40 + MenuWidth} {total / 2}";

            if (g.HasEntity) AddValuePanel(player, ui, g, total);

            openMenus.Add(player);
            CuiHelper.AddUi(player, ui);
        }

        // Position, rotation and scale as editable numbers, beside the menu and level with its top
        private void AddValuePanel(BasePlayer player, CuiElementContainer ui, Gizmo g, int menuHeight) {
            const int width = 250, label = 68, field = 54, rowHeight = 26, height = 4 * (rowHeight + 4) + MenuPad;
            var box = MenuName + ".values";
            int left = 40 + MenuWidth + MenuGap, top = menuHeight / 2;
            ui.Add(new CuiPanel {
                Image = { Color = "0.07 0.07 0.07 0.98" },
                RectTransform = { AnchorMin = "0.5 0.5", AnchorMax = "0.5 0.5",
                    OffsetMin = $"{left} {top - height}", OffsetMax = $"{left + width} {top}" }
            }, MenuName, box);

            void Caption(string text, int x, int y, int w, TextAnchor align) {
                var caption = new CuiLabel {
                    Text = { Text = text, FontSize = 13, Font = "robotocondensed-bold.ttf", Align = align, Color = "0.75 0.75 0.75 1" }
                };
                Place(caption.RectTransform, x, y, x + w, rowHeight);
                ui.Add(caption, box);
            }

            string[] kinds = { "position", "rotation", "scale" };
            for (int axis = 0; axis < 3; axis++)
                Caption("XYZ"[axis].ToString(), MenuPad + label + axis * (field + 4), MenuPad, field, TextAnchor.MiddleCenter);
            for (int row = 0; row < kinds.Length; row++) {
                int y = MenuPad + (row + 1) * (rowHeight + 4);
                Caption(T(player, char.ToUpper(kinds[row][0]) + kinds[row].Substring(1)), MenuPad, y, label, TextAnchor.MiddleLeft);
                for (int axis = 0; axis < 3; axis++) {
                    int x = MenuPad + label + axis * (field + 4);
                    var background = new CuiPanel { Image = { Color = ButtonColour } };
                    Place(background.RectTransform, x, y, x + field, rowHeight);
                    string name = $"{box}.{row}{axis}";
                    ui.Add(background, box, name);
                    if (kinds[row] == "scale" && !CanScale) {
                        var unavailable = new CuiButton {
                            Button = { Command = $"{MenuCommand} noscale", Color = "0 0 0 0" },
                            Text = { Text = "-", FontSize = 13, Align = TextAnchor.MiddleCenter, Color = "1 1 1 0.25" }
                        };
                        Place(unavailable.RectTransform, 0, 0, field, rowHeight);
                        ui.Add(unavailable, name);
                        continue;
                    }
                    ui.Add(new CuiElement {
                        Parent = name,
                        Components = {
                            new CuiInputFieldComponent {
                                Text = FormatValue(kinds[row], Value(g, kinds[row])[axis]),
                                Command = $"{MenuCommand} set {kinds[row]} {axis}",
                                FontSize = 13, Align = TextAnchor.MiddleCenter, Color = "1 1 1 1",
                                CharsLimit = 10, NeedsKeyboard = true
                            },
                            new CuiRectTransformComponent { AnchorMin = "0 0", AnchorMax = "1 1" }
                        }
                    });
                }
            }
        }

        // Position is that of the gizmo, so it follows the pivot setting
        private Vector3 Value(Gizmo g, string kind) =>
            kind == "position" ? g.Position : kind == "rotation" ? g.Entity.transform.rotation.eulerAngles : GetScale(g.Entity);

        private static string FormatValue(string kind, float value) =>
            value.ToString(kind == "rotation" ? "0.#" : kind == "scale" ? "0.###" : "0.##", CultureInfo.InvariantCulture);

        // A typed value. Leaving a field unchanged also sends it, which must not round the object's value.
        private void SetValue(BasePlayer player, Gizmo g, string kind, int axis, string text) {
            if (axis < 0 || axis > 2 || (kind != "position" && kind != "rotation" && kind != "scale")) return;
            if (!float.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float typed)) return;
            if (float.IsNaN(typed) || Mathf.Abs(typed) > 10000f) return;
            Vector3 value = Value(g, kind);
            if (FormatValue(kind, typed) == FormatValue(kind, value[axis])) return;

            var ent = g.Entity;
            Vector3 localPivot = ent.transform.InverseTransformPoint(g.Position);
            if (kind == "position") {
                RememberHome(g);
                Vector3 position = ent.transform.position;
                position[axis] += typed - value[axis];
                ent.transform.position = position;
            } else {
                value[axis] = kind == "scale" ? Mathf.Clamp(typed, MinScale, MaxScale) : typed;
                if (kind == "rotation") ent.transform.rotation = Quaternion.Euler(value);
                else SetScale(ent, value);
                KeepPivot(g, localPivot);
            }
            Commit(ent);
            UpdateFrame(player, g);
            OpenMenu(player, g); // shows the new numbers, and stays open for the next one
        }

        private const int ItemTitleSize = 40;

        // An object's picture and name. Without a matching item there is only its internal name.
        private void AddItemTitle(CuiElementContainer ui, string parent, BaseEntity ent,
                                  int left, int top, int right, int size, int fontSize) {
            var item = ItemFor(ent);
            int textLeft = left + 2;
            if (item != null) {
                ui.Add(new CuiElement {
                    Parent = parent,
                    Components = {
                        new CuiImageComponent { ItemId = item.itemid, SkinId = ent.skinID },
                        Area(left, top, left + size, size)
                    }
                });
                textLeft = left + size + MenuGap;
            }
            var name = new CuiLabel {
                Text = { Text = item != null ? item.displayName.english : ent.ShortPrefabName, FontSize = fontSize,
                    Font = "robotocondensed-bold.ttf", Align = TextAnchor.MiddleLeft, Color = "1 1 1 1" }
            };
            Place(name.RectTransform, textLeft, top, right, size);
            ui.Add(name, parent);
        }

        // Which item places each deployable, by prefab. Built the first time it's needed.
        private Dictionary<string, ItemDefinition> deployables = null!;

        private ItemDefinition ItemFor(BaseEntity ent) {
            if (deployables == null) {
                deployables = new Dictionary<string, ItemDefinition>();
                foreach (var definition in ItemManager.itemList) {
                    var deploy = definition.GetComponent<ItemModDeployable>();
                    if (deploy != null) deployables[deploy.entityPrefab.resourcePath] = definition;
                }
            }
            return deployables.TryGetValue(ent.PrefabName, out var item) ? item : null!;
        }

        // A rectangle given from the parent's top left corner: left edge, top, right edge, height
        private static void Place(CuiRectTransformComponent rect, int left, int top, int right, int height) {
            rect.AnchorMin = rect.AnchorMax = "0 1";
            rect.OffsetMin = $"{left} {-top - height}";
            rect.OffsetMax = $"{right} {-top}";
        }

        private static CuiRectTransformComponent Area(int left, int top, int right, int height) {
            var rect = new CuiRectTransformComponent();
            Place(rect, left, top, right, height);
            return rect;
        }

        // ---- Menu icons: small white PNGs, stored on the server once and referred to by id ----
        private readonly Dictionary<string, string> iconIds = new Dictionary<string, string>();

        private void StoreIcons() {
            foreach (var icon in Icons)
                // StoreByCrc gives each image its own slot; Store with one part number would overwrite the last
                iconIds[icon.Key] = FileStorage.server.StoreByCrc(CommunityEntity.ServerInstance.net.ID,
                    FileStorage.Type.png, System.Convert.FromBase64String(icon.Value)).ToString();
        }

        private static readonly Dictionary<string, string> Icons = new Dictionary<string, string> {
            { "world", "iVBORw0KGgoAAAANSUhEUgAAADAAAAAwCAYAAABXAvmHAAABZUlEQVR42u1Z2w3DIAxkEBbJIAySRRjEg7AIg1AqJVKFwNiQqNjCkj9aYeLz43iZlJKRrGYD2ADWAWCzuqw+K1x6y/3bX2PsSgDOrCHxJVy2fwPw/XhM8xJngIwYHQ85XgNyvA3AMRyCHztg2Lm3AABSy5jzmH0ggH8EACC1e1b+b81Tlt6J9BI8BcA1nL+pMFScwhq/zMBNwXGknCgNi0XGMqLfyoLtZPqYARA7DpYR9QQAvpOxyAmKYaQ7VlZQ4ESrkVWorOiRWpaG2XDlmFKopNCzIxMDt9k4keSwWi1zJHJofSAQ2MAx2KcXIMr8gQqAyix+YgV1xObHGKsJgDr5SANzy68bpJnIwmAD1xoZRjNFccz+EYDtjeNs2lYQEoDVRT8A8SUkvonF06j4hUz8VkL8Zk7Fdlr8gUbFkVL8oV7FtYr4iy0VV4sqLndVXK+reOBQ8cSk5pFPzTPrfqnfACTrByBo6lgkLbDZAAAAAElFTkSuQmCC" },
            { "local", "iVBORw0KGgoAAAANSUhEUgAAADAAAAAwCAYAAABXAvmHAAABD0lEQVR42u2a3Q3DIAyEGaSLdCwWyVgskkFoHvxUlQjo3TkhRkKKFGH5I/zY56Raa7pzTwGwMEA+erGe7wTwNqe/W7F3lwVoOU4FUTpOAfln8Ovo24mDu639bM+ttpktGUCv4782NRwE6XiPEwgbUwDo2Zv9isMA1PWLADkzvKuOwo6TbG9NVMtgETk+AlJGAOoFASoCwGsJwQFUmxgG4HWMwgC8LjIogEcoQQFQBnNUAEU4LQFgJjRSAEZK6QIgtREAARAAARAAAdAzkHKLTtzm0qQeHU8NJfUIWQUZ0Q7LKghhC5lTuEiLjKxOKu6y8mqZvM5WNugFDom29OgS0zJFvmXKrMsUuuNfiUcBfAA4fmDewf01JwAAAABJRU5ErkJggg==" },
            { "scale", "iVBORw0KGgoAAAANSUhEUgAAADAAAAAwCAYAAABXAvmHAAAAwUlEQVR42u3ZSwqAMAwE0BzEa+XKvVZ04aIItf8mA1PIUp1HiyQqZibIJQQQQMDRB15PJetf6b3WHTASPkdAAwz5CIUB1EqRAYq8A4p8hErhFQHwF16iA2rhQwNawocFtIYPCegJHw7QGz4UYCT8t3dya+ZGw+e9k1s7PRN+eKCZ7RhrS23zRAYTvgSACX8aIF6AVWMjDKD0EoABrL4PAQQQQAABBBBAgCcAvp2GA+wYKdNJwOqhvvhJhP+JCSBgvm4vFrZ1ghGHqgAAAABJRU5ErkJggg==" },
            { "origin", "iVBORw0KGgoAAAANSUhEUgAAADAAAAAwCAYAAABXAvmHAAAAs0lEQVR42u3ZwQ3DIAyFYQZhybcWg2Qtt5V6aKseII7qR/Vb8pXwWUkEdouItnM2AAAA/D+g3/OI38fxfHYaULH5V0QaUB0Alha8IAEAAAAAAAAAAAAAAAAAwKMjoC8LaqZbUA3QxF1VroCxcOEebgDFesgF0BOtj+4AUAIgB8AIz5gGBIDi5u4w3Hzf8SM+PeBw+Y2mJjTaqfquR4lLZmRyr/zKcXp8VFyV7zxzYgAA3vMG+Qolvb6RNJMAAAAASUVORK5CYII=" },
            { "center", "iVBORw0KGgoAAAANSUhEUgAAADAAAAAwCAYAAABXAvmHAAABKklEQVR42u2aiwnEMAhAO0gWcZAMkkU6SAZxkQ6SayEHpWjzuaQ9xYBQ6Cc+q8Z8lpTSIlkWA+DF7YJZnESAQ/FvQ4kA12YABmAAAgBgl7BLJABivgf/CBAuabPUML/zOgA0Kk6BwFsAPo1r/mmAyCiynfwcCUuH/ExiYuQRAH+jeG0txIH42QDAKO86iz0KAmYCIKH8r4lgIwJ7CkAYZPmaPxFmAGBvJx3GwdEAMMF1Sq4EIwFCo/UPt1izUlu+doP7aAKIDdbhskspZqBnXKDydm0JwCmz3ry3FubPzX3fBWnNh2p8uSZ2uvtWBSDehcQHseo0Kn4gE19KqCjmxJfTKiY04qeUKib1KpZVVCxsqVhaVLO4a/sDBmAACgHEb3SLP2pgp1Vq5APfNMhBqTx39AAAAABJRU5ErkJggg==" },
            { "drop", "iVBORw0KGgoAAAANSUhEUgAAADAAAAAwCAYAAABXAvmHAAAA2ElEQVR42u3Z0Q3DIAwEUAZhEQa5lVmLNlL70Qg3jrBNSM4SPxWq7kUp2GpqraWVVyLgxoD8XvWz8oqALfi36oqAfRFAAAEEEEAAAQQQQAABP4NKMQCUkcFndFDZCgMA7PbUGQAJcQRAZ08IoLR+4QQAwneUqB8xFAgJAOUDcD+FjoL0AKbhLY7Rf4E0nw2Ft7oHpGCawlUuMswIb30TIzq8RyuByPBevRCiwns2c4gI792NFmXTx/8HCCCAgBsCsjB5zSpxXj4zNl4B8RzA8q8QTyECngJ4AZINVIPvwk9eAAAAAElFTkSuQmCC" },
            { "position", "iVBORw0KGgoAAAANSUhEUgAAADAAAAAwCAYAAABXAvmHAAAA1UlEQVR42u2Z0Q3DMAhEPYgXYRCvzFpuP/qVOmqxDOLIIfEdnhS4M7Q5Z0PORgAC5AWQd+onBQ1gzO8YKACr4t0gIot3gYgu/jjEyYa1hmQC0A0AzQxwN4XSAvTFzL/GVRt6diFbAUApMQEIcGPMuiNAtxrAHYVVRwC1KvaOPYgE+Amx423EEUCs3sla/AhoYtO3TxmzqJB/ADQxgD4CAP4Xgm/iEmO0hJCVsBIlzBzfAwQgwAPWKvCLLfjVIvxyF369XuLAUeLEVOLIV+LMyks9AVDyBSdBv23abhp1AAAAAElFTkSuQmCC" },
            { "rotation", "iVBORw0KGgoAAAANSUhEUgAAADAAAAAwCAYAAABXAvmHAAABc0lEQVR42u2Z7Q2EIAyGHaSLOAiDuIiDdBAWcRDuTDC5ENBWX8CeNmnuhznsQz8sZQghDJYVvSB91Ud1FgFWw39ltg6wyhI9YyaElpCXyQLABsEFCEZ7A228i3FfAoCHFGKR8cDgnPg7AFAhaU0ATOGajD0B9sKFYx5Q/M2J65nEvFMiKUnm6sZrAbgQy5SpRE2M1wBMhXDJVaRmxksBSGh8qZVwvXshryiBvqXxEoBcSJCwnR4BH0h3FYBbt8dRZ+k7jxbS7D5S0472FIATJm4NZWkuSd3YJCF3Nm8+A8CdwidXuvkMgJfGYSVNzxBqgHAjgPBIgOVGAP6RSWy+jJr/kPVqJUhTQLQ7MTVu5A49j26na+z+2PJAgx4OH74LfaREJq7I2+hDPdJ4Ub7VGKsgxpPizUENtmYlCO2MJ1WerTlazBntBP83MdyF3eD0Gq/D8qjXBccWLpfH7DWvmHxyJOT4rOt4/e9v6l+AF+AFaKwfWxdwKrrVngEAAAAASUVORK5CYII=" },
            { "resize", "iVBORw0KGgoAAAANSUhEUgAAADAAAAAwCAYAAABXAvmHAAAAd0lEQVR42u3ZsQ2AMAwEwAzC/qNkLUNBQYGUJiI2OUvufcUX1reIaJW3AQDMBxzX9sg3/b5tCMh4/BMxBGSf/QCrgwoAAAAAAAAAAAAAsA4w9YetBHj9YasBAmBBiAEAAAAAAAAA/gTQ0HwNKF/yla9ZNfUAOwFONkKNW6MO1YYAAAAASUVORK5CYII=" },
            { "copy", "iVBORw0KGgoAAAANSUhEUgAAADAAAAAwCAYAAABXAvmHAAAAo0lEQVR42u3Z0QqAIAyFYR+k93+UvdbqoiAkKHCbm/2C1/pBeuTUVLVVng0AAD/AdkxR/yHnWuaAiM3fEeaA6AHgDWB9AAHMBkj0IbYGXNe02zXqDXAPsuUBKZJ6BJAiqUcAKYIOwOygAwAAAAAAAAAACAL07/JygP5dnh4g1QHbQ/VR6hMKKaYAAAAAwGyBdLXK8oD01eLXfj9tucufegB/AOwrplWNueaw6wAAAABJRU5ErkJggg==" },
            { "duplicate", "iVBORw0KGgoAAAANSUhEUgAAADAAAAAwCAYAAABXAvmHAAAAxUlEQVR42u3ZSw6AIAwE0B7E+x+l10IXmhgTF9AyHcKQsFR58mmt1lqzlbsJIEA+4Li6N1zz+5lpAOTg34g0QFUT4A8wawMKUA1w1CaeBXiO6/RjFAWYFsi2AVBE7AiAImJHABQBT4DqgCdAJ2AkeFEBRtIHKkD6NQIIIEA+IJrkfY9YOCAjyXMBAlNLt4SG3kzlJvbVAX9LoGtqKwFWNRgBAABIOj0TAPmggRZnBUi8MU1ZZRsAbWmxt75PV9zVn3oBdgKcHgnqRc4j2UsAAAAASUVORK5CYII=" },
            { "height", "iVBORw0KGgoAAAANSUhEUgAAADAAAAAwCAYAAABXAvmHAAAA0ElEQVR42u3ZwQ2AIAwFUAZhEQf5K3et6oGDMdioxNCWT0JiPPEU2gJFVUvkXggg4D9APbro/CZtLK8BHgZ/RqwHCD+FGIUImAzY2vyV9hwKgM5iRBQAjIgC7wA8CIvwCsCL2A5vAHxIUPACwECWxWzAZgzsyTsdDbGjADG+6rXd/S3xBDhPiR6gh5gKqEa2vQNcs3T1WkpYgBC1EAEErLCIw4fR8IksfCkRvphLUU6n2NCk2FKm2NSnOFZJcbDFs1ECeEfGOzLekTEKEbAEYAeq/+SZg2vpcgAAAABJRU5ErkJggg==" },
            { "surface", "iVBORw0KGgoAAAANSUhEUgAAADAAAAAwCAYAAABXAvmHAAAAtUlEQVR42u3YUQrAIAiA4Q7SRTyIV+5abcH2MsZokZLxC77syQ9mZqnWmiJnArAxIJ9ZrswRAa3wO0pEwDMAAOhsWPkAyOzGtmjYFvoCeH4rKwN6YimADABktSbWH8XrqqeQehZvdYyqV/GWc0A9irceZPIyG7hOA9gBkAcnb89kzh4Ai+KHrxczrsmzA4D3ogIAAAAAAAAAAAAAwEYAq5XRZOX0Xhmnr5xbAsL/QjxsAQAQKA+VxbTL9xVaBQAAAABJRU5ErkJggg==" },
            { "delete", "iVBORw0KGgoAAAANSUhEUgAAADAAAAAwCAYAAABXAvmHAAABEUlEQVR42u3Z2w3DIAwFUAbxWl7Sg2QRBqH9aKUoUkMxvhdFGIkv8uAowTFxaa2VJ/eSgASsB8i7H228HZ9zlwM8kz8jlgNmWwKiAdHH7wuQyQUa1W6jFSq6IBD7AR7/Cp27XS4qLT4tkMs9LDIKXQEKACgSoAsAmoDBx/td9L8WXW/ckIB/FtjRCXu9cVeg8KYM5kgReuPmSTG8gAoAVDSgTk5wZLwiAEYEGAMggQBZAdBAgDIASgRoAhxf4xmAMQBCBEgDbepZgMIA1EBAZQHubjQDcH2FPQAjAIwJkIB0WlYCNGBDo0wAYms5dc3tARYAMCZACABp4N/r6FYSACzqhRf9mGVVSNk1C90J2B3wAlrfZJR+/QRWAAAAAElFTkSuQmCC" },
            { "close", "iVBORw0KGgoAAAANSUhEUgAAADAAAAAwCAYAAABXAvmHAAAAzklEQVR42u2YUQrDMAxDfZBeJAfRlXstb4N9lNINCpJBmwL+dfQa11Fc3V3OUQEIQAACEIAA/AvA9oz9HUsgZh3ybwqAV+LjAlE8Trn3CQAWBC7ySgBWXy+QxfedEmVtCKJ4qLsQY2Pah2AfPYZPsUpQv5gSz7jI7giCoAlUidrgWZhEPNNKfBMoE8/2Qp+EysQrzBwmxavcKKbEB+DXSsj6J7Zuo9YXmbWVsDZz1nba+kFj/aS0f9Tbj1XsB1v2o8VMpwMQgAAEIAABYMcDOJf60j+x6qcAAAAASUVORK5CYII=" },
        };

        private void CloseMenu(BasePlayer player) {
            if (openMenus.Remove(player)) CuiHelper.DestroyUi(player, MenuName);
        }

        // Anyone can type this in their console, so permissions are checked again here
        [ConsoleCommand(MenuCommand)]
        private void CmdMenu(ConsoleSystem.Arg arg) {
            var player = arg.Player();
            if (player == null) return;
            string action = arg.GetString(0);
            if (action == "set") {
                // The menu stays open while typing
                if (openMenus.Contains(player) && CanUse(player) && gizmos.TryGetValue(player, out var edited)
                    && edited.Active == Handle.None && edited.HasEntity && !Lost(edited) && CanEdit(player, edited.Entity))
                    SetValue(player, edited, arg.GetString(1), arg.GetInt(2, -1), arg.GetString(3));
                return;
            }
            if (action == "noscale") { Reply(player, "NoScaleManager"); return; } // the menu stays open
            CloseMenu(player);
            if (!CanUse(player) || !gizmos.TryGetValue(player, out var g) || g.Active != Handle.None) return;

            if (System.Enum.TryParse(action, out Mode mode)) { modes[player] = mode; return; }

            if (action == "origin") { centerPivot.Remove(player); return; }
            if (action == "center") { centerPivot.Add(player); return; }
            if (action == "surface") { if (!surfaceSnapToggled.Remove(player)) surfaceSnapToggled.Add(player); return; }

            var ent = g.Entity;
            if (!g.HasEntity || Lost(g) || !CanEdit(player, ent)) return;
            switch (action) {
                case "drop": Drop(player, g); return;
                case "delete": // ask first: it can't be undone
                    if (Has(player, DeletePermission)) OpenMenu(player, g, true);
                    return;
                case "deleteconfirm":
                    if (Has(player, DeletePermission)) { RemoveGizmo(player); ent.Kill(); }
                    return;
                case "copy": Copy(player, ent); return;
                case "duplicate": if (Has(player, DuplicatePermission)) Duplicate(player, ent); return;
                case "pasterotation": Paste(player, g, true, false, false); return;
                case "pastescale": Paste(player, g, false, true, false); return;
                case "pasteheight": Paste(player, g, false, false, true); return;
            }

            Vector3 localPivot = ent.transform.InverseTransformPoint(g.Position);
            if (action == "rotation") { ent.transform.rotation = Quaternion.identity; KeepPivot(g, localPivot); }
            else if (action == "scale") { Reset(player, g, Handle.ScaleAll); return; }
            else if (action == "position") {
                if (!homes.TryGetValue(ent, out var home)) { Reply(player, "NotMoved"); return; }
                ent.transform.position = home;
            }
            else return;
            Commit(ent);
        }

        // ---- Copy and paste settings, and duplicate ----
        // Height is the object's own origin, so things standing on their base line up
        private readonly Dictionary<BasePlayer, (Quaternion Rotation, Vector3 Scale, float Height)> clipboard =
            new Dictionary<BasePlayer, (Quaternion, Vector3, float)>();

        private void Copy(BasePlayer player, BaseEntity ent) =>
            clipboard[player] = (ent.transform.rotation, GetScale(ent), ent.transform.position.y);

        private void Paste(BasePlayer player, Gizmo g, bool rotation, bool scale, bool height) {
            if (!clipboard.TryGetValue(player, out var copied)) return;
            var ent = g.Entity;
            Vector3 localPivot = ent.transform.InverseTransformPoint(g.Position);
            if (rotation) ent.transform.rotation = copied.Rotation;
            if (scale && GetScale(ent) != copied.Scale) SetScale(ent, copied.Scale);
            KeepPivot(g, localPivot);
            if (height) {
                RememberHome(g); // so that position reset can undo it
                Vector3 position = ent.transform.position;
                position.y = copied.Height;
                ent.transform.position = position;
            }
            Commit(ent);
        }

        private readonly Dictionary<BasePlayer, float> nextDuplicate = new Dictionary<BasePlayer, float>();

        // A new object in the same spot, selected so it can be dragged away. Contents aren't copied.
        private void Duplicate(BasePlayer player, BaseEntity ent) {
            if (nextDuplicate.TryGetValue(player, out float next) && Time.realtimeSinceStartup < next) {
                Reply(player, "Cooldown");
                return;
            }
            nextDuplicate[player] = Time.realtimeSinceStartup + config.DuplicateCooldown;
            var copy = GameManager.server.CreateEntity(ent.PrefabName, ent.transform.position, ent.transform.rotation);
            if (copy == null) { Reply(player, "NoDuplicate"); return; }
            copy.OwnerID = player.userID;
            copy.skinID = ent.skinID;
            copy.Spawn();
            Vector3 scale = GetScale(ent);
            if (scale != Vector3.one) SetScale(copy, scale);
            RemoveGizmo(player);
            gizmos[player] = NewGizmo(player, copy);
        }

        // ---- Selection outline ----
        // The corners of the entity's own bounds, so the box turns and scales with it
        private static readonly Vector3[] corners = new Vector3[8]; // shared; used at once by each caller

        private static Vector3[] Corners(BaseEntity ent) {
            var b = ent.bounds;
            for (int i = 0; i < 8; i++)
                corners[i] = ent.transform.TransformPoint(b.center + Vector3.Scale(b.extents,
                    new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f)));
            return corners;
        }

        private const float CornerLength = 0.06f; // metres, whatever the object's size

        private static void DrawOutline(BasePlayer player, float t, BaseEntity ent) {
            var k = Corners(ent);
            var colour = new Color(1f, 0.55f, 0f); // orange
            // Only short marks at each corner. Corners that differ in exactly one bit share an edge.
            for (int i = 0; i < 8; i++)
                for (int bit = 1; bit < 8; bit <<= 1)
                    Line(player, k[i], Vector3.MoveTowards(k[i], k[i ^ bit], CornerLength), colour, t);
        }

        // ---- Drop to ground ----
        private void DropSelected(BasePlayer player) {
            if (gizmos.TryGetValue(player, out var g) && g.Active == Handle.None) Drop(player, g);
            else Reply(player, "SelectFirst");
        }

        private const int DropSamples = 9; // probes along each side of the object's footprint

        // Lowers (or lifts) the object until the first part of its hitbox rests on something
        private void Drop(BasePlayer player, Gizmo g) {
            var ent = g.Entity;
            if (!g.HasEntity || Lost(g) || !CanEdit(player, ent)) return;

            Physics.SyncTransforms();
            if (!TryHitboxLift(ent, out float lift)) lift = BoundsLift(ent);

            RememberHome(g);
            ent.transform.position += Vector3.up * lift;
            Commit(ent);
        }

        // For each probe: the underside of the hitbox, and the ground below it. The smallest gap wins.
        private bool TryHitboxLift(BaseEntity ent, out float lift) {
            lift = float.MinValue;
            var colliders = new List<Collider>();
            var area = new Bounds();
            foreach (var collider in ent.GetComponentsInChildren<Collider>()) {
                if (collider.isTrigger || !collider.enabled) continue;
                if (colliders.Count == 0) area = collider.bounds;
                else area.Encapsulate(collider.bounds);
                colliders.Add(collider);
            }
            if (colliders.Count == 0) return false;

            Vector3 min = area.min + Vector3.one * 0.01f, max = area.max - Vector3.one * 0.01f;
            for (int ix = 0; ix < DropSamples; ix++)
                for (int iz = 0; iz < DropSamples; iz++) {
                    float x = Mathf.Lerp(min.x, max.x, ix / (DropSamples - 1f));
                    float z = Mathf.Lerp(min.z, max.z, iz / (DropSamples - 1f));

                    // Aim up from just below to find the lowest part of the hitbox here
                    var up = new Ray(new Vector3(x, area.min.y - 1f, z), Vector3.up);
                    float underside = float.MaxValue;
                    foreach (var collider in colliders)
                        if (collider.Raycast(up, out var hit, area.size.y + 2f))
                            underside = Mathf.Min(underside, hit.point.y);
                    if (underside == float.MaxValue) continue; // nothing of the object above this spot

                    lift = Mathf.Max(lift, SurfaceUnder(ent, new Vector3(x, area.max.y, z)) - underside);
                }
            return lift > float.MinValue;
        }

        // The entity's own colliders, its children, and players: nothing to rest things on
        private static bool IsPartOf(BaseEntity ent, RaycastHit hit) {
            var other = hit.GetEntity();
            if (hit.collider.transform.IsChildOf(ent.transform) || other is BasePlayer) return true;
            return other != null && (other == ent || ent.children.Contains(other));
        }

        // Highest terrain or object below a point, ignoring the entity itself, its children and players
        private float SurfaceUnder(BaseEntity ent, Vector3 from) {
            float surface = TerrainMeta.HeightMap.GetHeight(from);
            int count = Physics.RaycastNonAlloc(from, Vector3.down, hits, 1000f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++) {
                var hit = hits[i];
                if (IsPartOf(ent, hit)) continue;
                surface = Mathf.Max(surface, hit.point.y);
            }
            return surface;
        }

        // For objects without a usable hitbox: the outline box's lowest corner, under its middle
        private float BoundsLift(BaseEntity ent) {
            Corners(ent);
            float bottom = corners[0].y, top = corners[0].y;
            foreach (var corner in corners) {
                bottom = Mathf.Min(bottom, corner.y);
                top = Mathf.Max(top, corner.y);
            }
            Vector3 middle = ent.transform.TransformPoint(ent.bounds.center);
            return SurfaceUnder(ent, new Vector3(middle.x, top, middle.z)) - bottom;
        }

        // For a finished edit
        private void Commit(BaseEntity ent) {
            ent.SendNetworkUpdateImmediate();
            Refresh(ent);
        }

        // Re-send the entity so clients also move its collider and model
        private void Refresh(BaseEntity ent) {
            Physics.SyncTransforms();
            if (ent.net?.group == null) return;
            foreach (var connection in ent.net.group.subscribers) {
                ent.DestroyOnClient(connection);
                ent.SendAsSnapshot(connection);
                foreach (var child in ent.children) child.SendAsSnapshot(connection);
            }
        }

        private static Vector3 PlaneNormal(Gizmo g, Handle h, Vector3 view) =>
            h == Handle.XY ? g.Frame * Vector3.forward : h == Handle.XZ ? g.Frame * Vector3.up :
            h == Handle.YZ ? g.Frame * Vector3.right : view;

        private static void PlaneAxes(Gizmo g, Handle h, out Vector3 a, out Vector3 b) {
            a = g.Frame * (h == Handle.YZ ? Vector3.up : Vector3.right);
            b = g.Frame * (h == Handle.XY ? Vector3.up : Vector3.forward);
        }

        // Where the aim ray currently is on the handle's line or plane
        private static bool DragPoint(Handle h, Gizmo g, Ray ray, out Vector3 point) {
            point = g.StartPosition;
            if (IsAxis(h)) {
                if (!ClosestOnAxis(g.StartPosition, Axis(g, h), ray, out float t)) return false;
                point += Axis(g, h) * t;
                return true;
            }
            // The center sphere has no plane of its own: it stays as far away as when it was grabbed
            if (h == Handle.Free) { point = ray.GetPoint(g.GrabDistance); return true; }
            if (!new Plane(g.DragNormal, g.StartPosition).Raycast(ray, out float dist) || dist > 100f) return false;
            point = ray.GetPoint(dist);
            return true;
        }

        // Distance along the axis to the point closest to the ray; fails when looking down the axis
        private static bool ClosestOnAxis(Vector3 origin, Vector3 axis, Ray ray, out float t) {
            Vector3 w = origin - ray.origin;
            float b = Vector3.Dot(axis, ray.direction);
            float denom = 1f - b * b;
            t = 0f;
            if (denom < 0.01f) return false;
            t = (b * Vector3.Dot(ray.direction, w) - Vector3.Dot(axis, w)) / denom;
            return true;
        }

        private static float DistanceToRay(Ray ray, Vector3 p) =>
            Vector3.Distance(p, ray.GetPoint(Mathf.Max(0f, Vector3.Dot(p - ray.origin, ray.direction))));

        private static Handle Pick(Gizmo g, Ray ray) {
            var plane = PickPlane(g, ray, Handle.XY);
            return plane != Handle.None ? plane : PickAxis(g, ray, Handle.X);
        }

        private const float PlaneMin = 0.2f, PlaneMax = 0.45f; // the plane squares, in gizmo sizes

        // first is the XY handle of either set; XZ and YZ follow it
        private static Handle PickPlane(Gizmo g, Ray ray, Handle first) {
            for (int i = 0; i < 3; i++) {
                Handle plane = Handle.XY + i;
                PlaneAxes(g, plane, out var a, out var b);
                if (!new Plane(PlaneNormal(g, plane, ray.direction), g.Position).Raycast(ray, out float dist)) continue;
                Vector3 local = ray.GetPoint(dist) - g.Position;
                float u = Vector3.Dot(local, a) / g.Size, v = Vector3.Dot(local, b) / g.Size;
                if (u > PlaneMin && u < PlaneMax && v > PlaneMin && v < PlaneMax) return first + i;
            }
            return Handle.None;
        }

        // first is the X handle of either set
        private static Handle PickAxis(Gizmo g, Ray ray, Handle first) {
            Handle best = Handle.None;
            float s = g.Size, bestDistance = 0.12f * s;
            for (var h = first; h <= first + 2; h++) {
                if (!ClosestOnAxis(g.Position, Axis(g, h), ray, out float t)) continue;
                float d = DistanceToRay(ray, g.Position + Axis(g, h) * Mathf.Clamp(t, 0.2f * s, 1.1f * s));
                if (d < bestDistance) { best = h; bestDistance = d; }
            }
            return best;
        }

        // ---- Adaptive redraw: draw less often when the server is struggling or drawing is expensive ----
        private const float SlowestRedraw = 0.2f;              // never slower than 5 per second
        private const float GoodFps = 60f, BadFps = 20f;       // full rate above good, slowest below bad
        private const float DrawBudget = 0.03f;                // drawing may use 3% of the server's time
        private float drawCost;                                // seconds per drawing pass, smoothed
        private int ticksToSkip, redrawTicks = 1;              // the interval in whole timer ticks

        private int RedrawTicks() {
            float fps = Performance.report.frameRate;
            float forFps = fps <= 0f ? Redraw // no reading yet
                : Mathf.Lerp(SlowestRedraw, Redraw, Mathf.InverseLerp(BadFps, GoodFps, fps));
            float forCost = drawCost / DrawBudget;
            float interval = Mathf.Clamp(Mathf.Max(forFps, forCost), Redraw, SlowestRedraw);
            return Mathf.RoundToInt(interval / Redraw); // nearest, so a small dip doesn't halve the rate
        }

        private void ReplyRate(BasePlayer player) {
            SendReply(player, string.Format(T(player, "Rate"), (1f / (redrawTicks * Redraw)).ToString("0.#"),
                Performance.report.frameRate, gizmos.Count, (drawCost * 1000f).ToString("0.00")));
        }

        private void DrawGizmos() {
            if (ticksToSkip > 0) { ticksToSkip--; return; }
            redrawTicks = RedrawTicks();
            ticksToSkip = redrawTicks - 1;
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            bool drew = false;

            foreach (var pair in gizmos) {
                BasePlayer player = pair.Key;
                Gizmo g = pair.Value;
                if (!HoldingTool(player)) { Erase(player, g); continue; }
                UpdateFrame(player, g);
                Vector3 p = g.Position;
                float s = g.Size, t = redrawTicks * Redraw + 0.01f; // lasts until the next pass
                var shape = g.Entity != null ? g.Entity.transform : null;
                var state = (p, g.Frame, g.ScaleMode, g.Hover,
                    shape != null ? shape.rotation : Quaternion.identity, shape != null ? shape.localScale : Vector3.one);
                bool busy = g.Active != Handle.None || g.Resetting != Handle.None ||
                    !state.Equals(g.Drawn) || Mathf.Abs(s - g.DrawnSize) > 0.02f * g.DrawnSize;
                if (busy) {
                    Erase(player, g);
                    g.NextIdleDraw = 0f;
                } else {
                    if (Time.realtimeSinceStartup < g.NextIdleDraw) continue;
                    g.NextIdleDraw = Time.realtimeSinceStartup + IdleRedraw;
                    g.LongLived = true;
                    t = IdleLifetime;
                }
                drew = true;
                g.Drawn = state;
                g.DrawnSize = s;
                Handle lit = g.Active != Handle.None ? g.Active : g.Hover;
                Color Tint(Handle h) => h == lit ? Color.yellow : ColorOf(h);

                if (g.ScaleMode) {
                    DrawScaleHandles(player, t, g, lit);
                } else {
                    for (var h = Handle.RotateX; h <= Handle.RotateZ; h++)
                        if (Shows(g, h)) DrawArc(player, t, Tint(h), g, h);
                    for (var h = Handle.X; h <= Handle.Z; h++)
                        if (Shows(g, h)) DrawArrow(player, t, Tint(h), p, Axis(g, h) * s);
                    for (var h = Handle.XY; h <= Handle.YZ; h++)
                        if (Shows(g, h)) DrawSquare(player, t, Tint(h), g, h);

                    if (Shows(g, Handle.Free)) DDraw.Sphere(player, p, 0.1f * s, Tint(Handle.Free), t, distanceFade: false, zTest: false);
                }

                if (g.Entity != null && g.Active == Handle.None) DrawOutline(player, t, g.Entity);

                if (g.Resetting != Handle.None) {
                    DrawProgress(player, t, g);
                } else if (IsScale(g.Active)) {
                    Text(player, ScaleLabelPosition(g), Values(g.CurrentScale, Mask(g.Active), "x"), t);
                } else if (IsRing(g.Active)) {
                    DrawAngle(player, t, g);
                } else if (g.Active != Handle.None) {
                    Line(player, g.StartPosition, p, Color.gray, t);
                    Vector3 moved = Quaternion.Inverse(g.Frame) * (p - g.StartPosition);
                    Text(player, MoveLabelPosition(g), Values(moved, Mask(g.Active), "m"), t);
                }
            }

            // Idle passes that draw nothing would make drawing look cheaper than it is
            if (drew) drawCost = Mathf.Lerp(drawCost, (float)(System.Diagnostics.Stopwatch.GetTimestamp() - started) / System.Diagnostics.Stopwatch.Frequency, 0.1f);
        }

        // Everything is drawn over the world, at full strength at any distance
        private static void Line(BasePlayer player, Vector3 from, Vector3 to, Color c, float t) =>
            DDraw.Line(player, from, to, c, t, distanceFade: false, zTest: false);

        private static void Text(BasePlayer player, Vector3 at, string text, float t, float scale = 1f) =>
            DDraw.Text(player, at, text, Color.white, t, distanceFade: false, zTest: false, scale: scale);

        private static void DrawArrow(BasePlayer player, float t, Color c, Vector3 from, Vector3 offset) =>
            DDraw.Arrow(player, from, from + offset, c, t, 0.1f * offset.magnitude, distanceFade: false, zTest: false);

        private static void DrawSquare(BasePlayer player, float t, Color c, Gizmo g, Handle h, float stretch = 1f) {
            PlaneAxes(g, h, out var a, out var b);
            a *= g.Size * stretch;
            b *= g.Size * stretch;
            Vector3 near = g.Position + (a + b) * PlaneMin, far = g.Position + (a + b) * PlaneMax;
            Vector3 alongA = g.Position + a * PlaneMax + b * PlaneMin, alongB = g.Position + a * PlaneMin + b * PlaneMax;
            Line(player, near, alongA, c, t);
            Line(player, alongA, far, c, t);
            Line(player, far, alongB, c, t);
            Line(player, alongB, near, c, t);
        }
    }
}
