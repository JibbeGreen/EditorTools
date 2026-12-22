#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using Greeny.Actors;
using Greeny.Core;
using Patterns;
using UnityEngine;

namespace Greeny.EditorTools
{
    /// <summary>
    /// invincible: the target can't die. By default it takes no damage either; with <c>takeDamage</c> it still gets hurt,
    /// but health stops just above zero. On the player (<c>@p</c>, the default) the protection follows possession to
    /// whichever body is active. Running the same command again turns it off. <c>kill</c> still works.
    /// </summary>
    internal static partial class EntityDevCommands
    {
        // How one Health is protected, and what to put back when it's released.
        private sealed class Protection
        {
            public bool TakeDamage;
            public bool WasInvincible;
            public NoDeathModifier Modifier;
        }

        /// <summary>Lets hits through but never the one that would take health to zero.</summary>
        private sealed class NoDeathModifier : IDamageModifier
        {
            private readonly Health _health;

            public NoDeathModifier(Health p_health) => _health = p_health;

            // 1 HP left, or a tenth of max for bodies with tiny health pools (pods, props).
            private float Floor => Mathf.Min(1f, _health.MaxHealth * 0.1f);

            public float ModifyDamage(in DamageInfo p_info, float p_damage) =>
                Mathf.Min(p_damage, Mathf.Max(0f, _health.CurrentHealth - Floor));
        }

        private static readonly Dictionary<Health, Protection> _protected = new();

        // Player mode: null = off, otherwise the takeDamage flag it follows the active actor with.
        private static bool? _playerMode;
        private static Health _playerHealth;
        private static EventBinding<ActiveActorChangeEvent> _activeActorBinding;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetInvincibleStatics()
        {
            if (_activeActorBinding != null) EventBus<ActiveActorChangeEvent>.Deregister(_activeActorBinding);
            _activeActorBinding = null;
            _protected.Clear();
            _playerMode = null;
            _playerHealth = null;
        }

        [DevCommand("invincible", "Can't die. takeDamage=true still loses health but stops just above 0. " +
                                  "On the player it follows possession. Run again to turn off. " + TargetHelp,
            Usage = "invincible [takeDamage=false] [target=@p]", Suggestions = nameof(SecondArgTargets))]
        [DevCommand("god", "Short for invincible. " + TargetHelp,
            Usage = "god [takeDamage=false] [target=@p]", Suggestions = nameof(SecondArgTargets))]
        private static void Invincible(bool p_takeDamage = false, string p_target = "@p")
        {
            string query = string.IsNullOrWhiteSpace(p_target) ? "@p" : p_target.Trim().ToLowerInvariant();
            if (query == "@p" || query == "@s")
            {
                TogglePlayerInvincible(p_takeDamage);
                return;
            }

            if (!TryResolve(p_target, out List<Entity> targets)) return;
            List<Health> healths = targets.Select(t => t.Health).Where(h => h != null).Distinct().ToList();
            if (healths.Count == 0)
            {
                DevConsole.LogWarning("Nothing there has health.");
                return;
            }

            // Same mode on everything already = toggle off; otherwise (re)apply the asked mode to all.
            bool turnOff = healths.All(h => _protected.TryGetValue(h, out Protection p) && p.TakeDamage == p_takeDamage);
            var changed = new List<string>();
            foreach (Health health in healths)
            {
                if (turnOff) Unprotect(health);
                else Protect(health, p_takeDamage);
                changed.Add(health.gameObject.name);
            }

            Report(turnOff ? "Invincible off:" : $"Invincible ({ModeName(p_takeDamage)}):", changed, "Nothing changed.");
        }

        private static void TogglePlayerInvincible(bool p_takeDamage)
        {
            if (_playerMode == p_takeDamage)
            {
                if (_playerHealth != null) Unprotect(_playerHealth);
                _playerHealth = null;
                _playerMode = null;
                if (_activeActorBinding != null) EventBus<ActiveActorChangeEvent>.Deregister(_activeActorBinding);
                _activeActorBinding = null;
                DevConsole.Log("Player invincibility off.");
                return;
            }

            Pawn player = ActivePlayer();
            if (player == null)
            {
                DevConsole.LogError("No active player (is there an ActorFacade in the scene?).");
                return;
            }

            _playerMode = p_takeDamage;
            if (_activeActorBinding == null)
            {
                _activeActorBinding = new EventBinding<ActiveActorChangeEvent>(OnActiveActorChanged);
                EventBus<ActiveActorChangeEvent>.Register(_activeActorBinding);
            }

            FollowPlayer(player);
            DevConsole.Log($"Player invincible ({ModeName(p_takeDamage)}), follows possession: {player.name}.");
        }

        private static void OnActiveActorChanged(ActiveActorChangeEvent p_event)
        {
            if (_playerMode == null) return;
            FollowPlayer(p_event.ActiveActor);
        }

        // Moves player-mode protection to p_player's Health (releasing the previous body's).
        private static void FollowPlayer(Pawn p_player)
        {
            Health health = p_player != null ? p_player.Health : null;
            if (_playerHealth != null && _playerHealth != health) Unprotect(_playerHealth);
            _playerHealth = health;
            if (health != null && _playerMode is bool takeDamage) Protect(health, takeDamage);
        }

        private static void Protect(Health p_health, bool p_takeDamage)
        {
            bool wasInvincible = p_health.Invincible;
            if (_protected.TryGetValue(p_health, out Protection existing))
            {
                wasInvincible = existing.WasInvincible;
                Unprotect(p_health);
            }

            var protection = new Protection { TakeDamage = p_takeDamage, WasInvincible = wasInvincible };
            if (p_takeDamage)
            {
                protection.Modifier = new NoDeathModifier(p_health);
                p_health.AddDamageModifier(protection.Modifier);
            }
            else
            {
                p_health.Invincible = true;
            }

            _protected[p_health] = protection;
        }

        private static void Unprotect(Health p_health)
        {
            if (!_protected.Remove(p_health, out Protection protection) || p_health == null) return;
            if (protection.Modifier != null) p_health.RemoveDamageModifier(protection.Modifier);
            p_health.Invincible = protection.WasInvincible;
        }

        private static string ModeName(bool p_takeDamage) => p_takeDamage ? "takes damage, can't die" : "no damage";
    }
}
#endif
