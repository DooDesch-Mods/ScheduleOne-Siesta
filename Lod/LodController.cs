using System;
using System.Collections.Generic;
using Siesta.Compat;
using Siesta.Config;
#if SNITCH
using Snitch.Api;                 // Profiler sub-section timing (Debug + EnableSnitch only)
#endif

namespace Siesta.Lod
{
    /// <summary>
    /// The re-evaluation loop. Driven from Core.OnUpdate each frame but budgeted: only a rolling window of
    /// NPCs is re-checked per frame, so the whole population is covered every few frames at a flat per-frame
    /// cost. Iterates the game's NPCManager.NPCRegistry with a cached-length index loop (no foreach/LINQ/alloc),
    /// computes the min squared distance to any player, an on-screen guard, and the hysteresis distance band,
    /// then asks LodLevers to apply the resulting tier.
    /// </summary>
    internal static class LodController
    {
        private static int _cursor;

        // Transient wake-failure backoff: a one-off navmesh hiccup must not pin an NPC Full for the whole session.
        // After a failed wake we keep the NPC Full but retry after RetryAfterSeconds; only once an NPC has failed
        // MaxConsecutiveFailures times in a row do we give up and keep it permanently Full.
        private const float RetryAfterSeconds = 60f;
        private const int MaxConsecutiveFailures = 3;
        private struct FailInfo { public float RetryAt; public int Count; }
        private static readonly Dictionary<int, FailInfo> _failed = new Dictionary<int, FailInfo>();

        // An NPC joins NPCManager.NPCRegistry in its Awake, but its FishNet spawn happens later - a mod-added NPC
        // can sit there for up to a second first, and the API that spawns it validates the NPC's component graph
        // at that moment. Touching one in that window is fatal: SetVisible(false) deactivates the Avatar
        // GameObject, the validation then finds no active Avatar and the NPC is refused for good. So an NPC only
        // becomes ours once it is spawned - which is the same gate vanilla puts on its own NPC work.
        private static bool IsSpawned(NPC npc)
        {
            try
            {
                var netObj = npc.NetworkObject;   // plain field read; null on an NPC that was never wired up
                return netObj != null && netObj.IsSpawned;
            }
            catch { return false; }
        }

        // True when this NPC should currently be held Full because of a recent wake failure (not yet due for retry,
        // or it has exhausted its retries). A due-for-retry NPC returns false so the normal path re-attempts it.
        private static bool IsFailHeld(int id)
        {
            if (!_failed.TryGetValue(id, out FailInfo fi)) return false;
            if (fi.Count >= MaxConsecutiveFailures) return true;       // permanent give-up
            return Time.unscaledTime < fi.RetryAt;                     // still backing off
        }

        // Record a wake failure: bump the consecutive count and arm the next retry.
        private static void NoteFailure(int id)
        {
            _failed.TryGetValue(id, out FailInfo fi);
            fi.Count++;
            fi.RetryAt = Time.unscaledTime + RetryAfterSeconds;
            _failed[id] = fi;
        }

        // Manual override (DEBUG console) for A/B measurement: Auto = normal distance-based culling; the Force*
        // modes pin EVERY NPC to one tier each tick so FPS can be compared cleanly (off=Full baseline).
        internal enum Control { Auto, ForceFull, ForceCosmetic, ForceDeep }
        internal static Control Mode = Control.Auto;
#if SNITCH
        // Snitch ablation lever 'siesta.lodsim': when set, Tick() returns immediately (all LOD work skipped, NPCs
        // left in their current tier) so the profiler can confirm the LOD sim itself is near-zero cost. Debug only.
        internal static bool SimDisabled;
#endif

        // Player-position snapshot (taken once per tick; the per-NPC inner loop is pure float math).
        private static Vector3[] _players = new Vector3[8];
        private static int _playerCount;

        // Cached main camera for the on-screen guard.
        private static Camera _cam;
        private static float _camRefreshAt;

        internal static void Tick()
        {
            // Master off / MP-disabled: ensure everything is restored, then idle.
            if (!Preferences.EnableLod)
            {
                if (LodRegistry.HasAny) RestoreAll("LOD disabled");
                return;
            }
            bool mp = Net.IsMultiplayer();
            if (mp && !Preferences.EnableInMultiplayer)
            {
                if (LodRegistry.HasAny) RestoreAll("multiplayer + EnableInMultiplayer off");
                return;
            }
#if SNITCH
            if (SimDisabled) return;   // ablation lever 'siesta.lodsim': skip all LOD work this frame
#endif

            // Manual A/B override: pin all NPCs to one tier (idempotent ApplyTier makes repeat passes cheap).
            if (Mode != Control.Auto)
            {
                ForceAll(Mode == Control.ForceFull ? LodState.Full
                    : Mode == Control.ForceCosmetic ? LodState.Cosmetic : LodState.Deep);
                return;
            }

            var reg = NPCManager.NPCRegistry;   // Il2CppSystem.Collections.Generic.List<NPC>
            if (reg == null) return;
            int n;
            try { n = reg.Count; } catch { return; }
            if (n == 0) return;

            SnapshotPlayers();
            if (_playerCount == 0) return;   // no player yet -> nothing to measure against

            RefreshCamera();
            bool authoritative = Net.IsAuthoritative();

            // Promote-only pre-pass: every frame, cheaply scan ALL NPCs and immediately promote any that should be
            // Full (close OR on-screen) but currently are not. This kills the re-promotion latency of the budgeted
            // round-robin (a fast 180deg turn would otherwise leave a now-visible NPC hidden/paused for up to
            // ceil(N/Budget) frames). Demotion + exemption work stays on the budgeted cursor below.
            //
            // The SCAN is cheap (one subtract + dot per NPC), but each promotion it performs is a real wake:
            // ResumeMovement, a navmesh re-seat, EnableSchedule and EnforceState - and EnforceState issues a
            // path request. The on-screen guard is a 60deg cone with no range limit, so one 180deg turn puts
            // most of the town back inside it at once; unbudgeted, that ran up to 200 wakes in a single frame.
            // NPCs actually within cosmetic distance still promote immediately - that set is bounded by geometry
            // and is the latency this pre-pass exists to remove. The far ones, Full only because they fell in the
            // cone, share the same per-frame budget the demotion pass uses and catch up over the next few frames.
            float cosPromote = Preferences.CosmeticDistance * Preferences.CosmeticDistance;
            bool respectOnScreen = Preferences.RespectOnScreen;
            int promoteBudget = Preferences.BudgetPerFrame;
            // Snitch (Debug): time the O(N) promote pre-pass apart from the budgeted round-robin so the profiler
            // shows where the (tiny, expected) LOD-sim cost actually lives.
#if SNITCH
            Profiler.Begin("Siesta.PromotePass");
            try {
#endif
            for (int i = 0; i < n; i++)
            {
                NPC npc;
                try { npc = reg[i]; } catch { continue; }
                if (npc == null || !IsSpawned(npc)) continue;
                int id;
                try { id = npc.GetInstanceID(); } catch { continue; }
                if (IsFailHeld(id)) continue;
                NpcModState st = LodRegistry.GetOrAdd(id, npc);
                if (st.Tier == LodState.Full && !st.MoveThrottled) continue;

                Vector3 pp;
                try { pp = npc.CenterPoint; } catch { continue; }
                bool near = MinSqrDistToPlayer(pp) < cosPromote;
                // A throttled NPC that comes close steps at the engine's rate again in this very frame. One that is
                // throttled because it stands stuck stays so; the budgeted pass releases it once it moves again.
                if (near && st.MoveThrottled && !st.ThrottledWhileStuck) ReleaseThrottle(npc, st);
                if (st.Tier == LodState.Full) continue;
                if (!near)
                {
                    // Far: only the on-screen guard is keeping it Full, and that is the case that arrives in
                    // whole-population bursts. Spend the budget; whatever is left over is picked up next frame
                    // (and by the budgeted cursor below regardless).
                    if (!respectOnScreen || !IsOnScreen(pp)) continue;
                    if (promoteBudget <= 0) continue;
                    promoteBudget--;
                }

                try
                {
                    LodLevers.ApplyTier(npc, st, LodState.Full, authoritative);
                    if (st.WakeFailed) HandleWakeFailure(npc, st, id);
                }
                catch (Exception e)
                {
                    // ApplyTier guards every call into game code, so reaching here means one of OUR steps broke.
                    // Arm the backoff either way: without it this NPC is retried on the very next frame, forever.
                    LodLog.Vanilla("promote pre-pass", id, e);
                    NoteFailure(id);
                    LodLevers.ForceFull(npc, st);
                }
            }
#if SNITCH
            } finally { Profiler.End("Siesta.PromotePass"); }
#endif

            int steps = Math.Min(Preferences.BudgetPerFrame, n);
#if SNITCH
            Profiler.Begin("Siesta.Budgeted");
            try {
#endif
            for (int s = 0; s < steps; s++)
            {
                if (_cursor >= n) _cursor = 0;
                NPC npc;
                try { npc = reg[_cursor]; } catch { _cursor++; continue; }
                _cursor++;
                if (npc == null || !IsSpawned(npc)) continue;
                Evaluate(npc, authoritative);
            }
#if SNITCH
            } finally { Profiler.End("Siesta.Budgeted"); }
#endif
        }

        private static void Evaluate(NPC npc, bool authoritative)
        {
            int id;
            try { id = npc.GetInstanceID(); } catch { return; }

            NpcModState st = LodRegistry.GetOrAdd(id, npc);

            if (IsFailHeld(id))
            {
                if (st.Tier != LodState.Full) LodLevers.ForceFull(npc, st);
                return;
            }

            st.Resolve(npc);

            // Reconcile stale bookkeeping: if the game itself re-showed the NPC (e.g. it exited a building / car),
            // our st.Hidden flag is stale - clear it so we don't think we still own its visibility.
            if (st.Hidden)
            {
                try { if (npc.isVisible) st.Hidden = false; } catch { }
            }

            Vector3 pos;
            try { pos = npc.CenterPoint; } catch { return; }

            float d2 = MinSqrDistToPlayer(pos);
            bool onScreen = IsOnScreen(pos);
            UpdateThrottle(npc, st, d2, authoritative);

            LodState desired = Decide(npc, st, d2, onScreen, authoritative);
            if (desired == st.Tier) return;

            try
            {
                LodLevers.ApplyTier(npc, st, desired, authoritative);
                if (st.WakeFailed) HandleWakeFailure(npc, st, id);
            }
            catch (Exception e)
            {
                LodLog.Vanilla("ApplyTier", id, e);
                NoteFailure(id);
                LodLevers.ForceFull(npc, st);
            }
        }

        /// <summary>Movement throttle by distance alone: an NPC past the cosmetic distance (plus hysteresis) steps its
        /// NPCMovement at MoveThrottle.Interval, on screen or not; inside the cosmetic distance it steps every physics
        /// step again. Only the server runs that method's body, police keep full rate for pursuits, and a ragdolled
        /// NPC keeps full rate because its recovery timer counts physics steps.</summary>
        private static void UpdateThrottle(NPC npc, NpcModState st, float d2, bool authoritative)
        {
            bool want = false;
            if (authoritative && Preferences.ThrottleFarMovement && !MoveThrottle.Off && st.Officer == null)
            {
                float cos = Preferences.CosmeticDistance;
                float edge = st.MoveThrottled ? cos : cos + Preferences.Hysteresis;
                // Far NPCs, and near ones that stand on a destination they cannot path to: those re-plan the path
                // in every physics step while standing still, so a slower re-plan cannot be seen.
                bool far = d2 >= edge * edge;
                bool stuck = !far && IsStuckOnDestination(npc, st);
                st.ThrottledWhileStuck = stuck;
                if (far || stuck)
                {
                    bool ragdolled = true;
                    try { ragdolled = npc.Avatar != null && npc.Avatar.Ragdolled; }
                    catch (Exception e) { LodLog.Vanilla("Avatar.Ragdolled", st.Id, e); }
                    want = !ragdolled;
                }
            }
            if (want == st.MoveThrottled) return;
            if (!want) { ReleaseThrottle(npc, st); return; }
            try
            {
                NPCMovement mv = npc.Movement;
                if (mv == null) return;
                MoveThrottle.Throttle(mv);
                st.MoveThrottled = MoveThrottle.IsThrottled(mv);
            }
            catch (Exception e) { LodLog.Vanilla("throttle movement", st.Id, e); }
        }

        /// <summary>The state in which vanilla <c>NPCMovement.UpdateDestination</c> calls <c>SetDestination</c> again in
        /// every physics step: a destination, no movement, no path being computed, free to move, not on a ladder.</summary>
        private static bool IsStuckOnDestination(NPC npc, NpcModState st)
        {
            try
            {
                NPCMovement mv = npc.Movement;
                if (mv == null || !mv._hasDestination || mv.IsMoving || !mv.CanMove || mv.IsOnLadder) return false;
                var agent = mv._agent;
                return agent != null && !agent.pathPending;
            }
            catch (Exception e)
            {
                LodLog.Vanilla("movement state", st.Id, e);
                return false;
            }
        }

        private static void ReleaseThrottle(NPC npc, NpcModState st)
        {
            st.MoveThrottled = false;
            st.ThrottledWhileStuck = false;
            try { MoveThrottle.Release(npc.Movement); }
            catch (Exception e) { LodLog.Vanilla("release movement throttle", st.Id, e); }
        }

        /// <summary>A wake left the agent off-navmesh: keep the NPC Full and arm the retry backoff, so the same
        /// failing wake is not attempted again on the very next frame.</summary>
        private static void HandleWakeFailure(NPC npc, NpcModState st, int id)
        {
            st.WakeFailed = false;
            NoteFailure(id);
            Core.Log?.Warning($"NPC {id} wake failed - keeping Full, will retry in {RetryAfterSeconds:F0}s.");
#if SNITCH
            Profiler.Log("Siesta", $"NPC {id} wake failed - kept Full, retry in {RetryAfterSeconds:F0}s.", LogLevel.Warning);
#endif
            LodLevers.ForceFull(npc, st);
        }

        /// <summary>Distance band with hysteresis (promote inside the threshold, demote only past threshold+margin),
        /// then capped by the on-screen guard, the deep-cull eligibility (toggle, authority, exemptions) and the
        /// cosmetic toggle.</summary>
        private static LodState Decide(NPC npc, NpcModState st, float d2, bool onScreen, bool authoritative)
        {
            if (onScreen && Preferences.RespectOnScreen)
            {
                return LodState.Full;
            }

            float cos = Preferences.CosmeticDistance;
            float deep = Preferences.DeepDistance;
            float h = Preferences.Hysteresis;
            float cosP = cos * cos;
            float cosD = (cos + h) * (cos + h);
            float deepP = deep * deep;
            float deepD = (deep + h) * (deep + h);

            LodState band;
            switch (st.Tier)
            {
                case LodState.Full:
                    band = d2 >= deepD ? LodState.Deep : (d2 >= cosD ? LodState.Cosmetic : LodState.Full);
                    break;
                case LodState.Cosmetic:
                    band = d2 < cosP ? LodState.Full : (d2 >= deepD ? LodState.Deep : LodState.Cosmetic);
                    break;
                default: // Deep
                    band = d2 < cosP ? LodState.Full : (d2 < deepP ? LodState.Cosmetic : LodState.Deep);
                    break;
            }

            if (band == LodState.Deep)
            {
                string reason = !authoritative ? "not-host" : Exemptions.Reason(npc, st);
                st.ExemptReason = reason;
                if (!(Preferences.UseDeepCull && reason == null))
                {
                    band = Preferences.UseCosmeticCull ? LodState.Cosmetic : LodState.Full;
                }
            }
            if (band == LodState.Cosmetic && !Preferences.UseCosmeticCull)
            {
                band = LodState.Full;
            }
            return band;
        }

        private static float MinSqrDistToPlayer(Vector3 p)
        {
            float best = float.MaxValue;
            for (int i = 0; i < _playerCount; i++)
            {
                float d2 = (_players[i] - p).sqrMagnitude;
                if (d2 < best) best = d2;
            }
            return best;
        }

        private static void SnapshotPlayers()
        {
            _playerCount = 0;
            try
            {
                var list = Player.PlayerList;
                if (list != null && list.Count > 0)
                {
                    int c = list.Count;
                    for (int i = 0; i < c; i++)
                    {
                        Player p = list[i];
                        if (p == null) continue;
                        var t = p.transform;
                        if (t == null) continue;
                        Add(t.position);
                    }
                }
                if (_playerCount == 0)
                {
                    Player local = Player.Local;
                    if (local != null && local.transform != null) Add(local.transform.position);
                }
            }
            catch { /* leave _playerCount as-is */ }
        }

        private static void Add(Vector3 v)
        {
            if (_playerCount >= _players.Length) return;
            _players[_playerCount++] = v;
        }

        // The on-screen guard must look through the player's own camera. Camera.main is the first enabled camera
        // tagged MainCamera, and a mod that adds one (a minimap camera above the player, for example) turns the
        // guard toward that view: NPCs the player looks at then stay hidden, enemies included.
        internal static bool UseMainCameraTag;   // DEBUG console only: the lookup of 1.3.3 and earlier
        private static bool _camFallbackLogged;

        private static void RefreshCamera()
        {
            if (_cam != null && Time.unscaledTime < _camRefreshAt) return;
            _camRefreshAt = Time.unscaledTime + 2f;
            _cam = null;
            if (!UseMainCameraTag)
            {
                try
                {
                    var pc = PlayerSingleton<PlayerCamera>.Instance;
                    if (pc != null) _cam = pc.Camera;
                }
                catch (Exception e) { LodLog.Vanilla("PlayerCamera", 0, e); }
            }
            if (_cam != null) return;
            try { _cam = Camera.main; }
            catch (Exception e) { LodLog.Vanilla("Camera.main", 0, e); }
            if (!_camFallbackLogged && !UseMainCameraTag)
            {
                _camFallbackLogged = true;
                Core.Log?.Warning("LOD: the player camera is not there; the on-screen guard uses Camera.main ("
                    + (_cam != null ? _cam.name : "none") + ") until it is.");
            }
        }

        /// <summary>The camera the on-screen guard looks through (DEBUG console).</summary>
        internal static Camera GuardCamera
        {
            get { _camRefreshAt = 0f; RefreshCamera(); return _cam; }
        }

        /// <summary>Clears the cached camera so the next tick looks it up again (DEBUG console).</summary>
        internal static void ForgetCamera() { _cam = null; _camRefreshAt = 0f; }

        // Generous forward-cone test: only used to AVOID culling something the player is looking at, so a
        // loose cone (and "unknown -> off-screen") errs toward keeping distant unseen NPCs cullable.
        private static bool IsOnScreen(Vector3 p)
        {
            Camera cam = _cam;
            if (cam == null) return false;
            try
            {
                var ct = cam.transform;
                Vector3 to = p - ct.position;
                float dist = to.magnitude;
                if (dist < 0.001f) return true;
                float dot = Vector3.Dot(ct.forward, to / dist);
                return dot > 0.5f;   // ~60deg half-angle around view direction
            }
            catch
            {
                return false;
            }
        }

        // ----- lifecycle / debug -----

        internal static void RestoreAll(string reason)
        {
            try
            {
                LodRegistry.RestoreAll();
                _failed.Clear();
                _cursor = 0;
#if SNITCH
                Profiler.Log("Siesta", "restored all NPCs to vanilla (" + reason + ")");
#endif
            }
            catch (Exception e)
            {
                LodLog.Vanilla("RestoreAll", 0, e);
            }
        }

        internal static void Reset()
        {
            LodRegistry.Reset();
            LodLog.Reset();   // instance ids are re-issued with the next scene; the old tallies say nothing about it
            _failed.Clear();
            _cursor = 0;
            _cam = null;
        }

        /// <summary>Debug helper: force every NPC to a tier now (deep is still authority-gated).</summary>
        internal static void ForceAll(LodState target)
        {
            var reg = NPCManager.NPCRegistry;   // Il2CppSystem list
            if (reg == null) return;
            int n;
            try { n = reg.Count; } catch { return; }
            bool authoritative = Net.IsAuthoritative();
            for (int i = 0; i < n; i++)
            {
                NPC npc;
                try { npc = reg[i]; } catch { continue; }
                if (npc == null || !IsSpawned(npc)) continue;
                int id;
                try { id = npc.GetInstanceID(); } catch { continue; }
                if (IsFailHeld(id)) continue;
                NpcModState st = LodRegistry.GetOrAdd(id, npc);
                st.Resolve(npc);
                LodState t = target;
                if (t == LodState.Deep)
                {
                    string reason = !authoritative ? "not-host" : Exemptions.Reason(npc, st);
                    st.ExemptReason = reason;
                    if (reason != null) t = LodState.Cosmetic;
                }
                try { LodLevers.ApplyTier(npc, st, t, authoritative); } catch { }
            }
        }
    }
}
