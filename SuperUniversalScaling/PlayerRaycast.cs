using System;
using ABI_RC.Core;
using ABI_RC.Core.InteractionSystem;
using ABI_RC.Core.Player;
using UnityEngine;

namespace Astro.SuperUniversalScaling
{
    internal static class PlayerRaycast
    {
        // ControllerRay only includes network players while selection is enabled. Include them
        // even with menus closed, and skip unrelated triggers without looking through walls.
        internal static PlayerBase Find(Ray ray, ControllerRay controller)
        {
            int mask = (controller != null ? (int)controller.generalMask : Physics.DefaultRaycastLayers)
                       | (1 << CVRLayers.PlayerNetwork);
            mask &= ~((1 << CVRLayers.IgnoreRaycast) | (1 << CVRLayers.UI) | (1 << CVRLayers.PlayerLocal)
                      | (1 << CVRLayers.MirrorReflection) | (1 << CVRLayers.UIInternal));

            // Only cast on a copy attempt. Get all hits so dense trigger volumes can't hide a nearer hit.
            RaycastHit[] hits = Physics.RaycastAll(ray, 100f, mask, QueryTriggerInteraction.Collide);
            Array.Sort(hits, HitDistance.Instance);
            foreach (RaycastHit hit in hits)
            {
                Collider collider = hit.collider;
                if (collider == null) continue;
                PlayerBase hitPlayer = collider.GetComponentInParent<PlayerBase>();
                if (hitPlayer != null)
                {
                    if (hitPlayer.IsLocalPlayer) continue;
                    return hitPlayer;
                }
                if (!collider.isTrigger) return null;
            }
            return null;
        }

        private sealed class HitDistance : System.Collections.Generic.IComparer<RaycastHit>
        {
            internal static readonly HitDistance Instance = new HitDistance();
            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }
    }
}
