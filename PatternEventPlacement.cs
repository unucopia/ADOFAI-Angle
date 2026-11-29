using System;
using System.Collections.Generic;
using System.Linq;
using ADOFAI;
using HarmonyLib;
using UnityEngine;

namespace Angle
{
    internal static class PatternEventPlacement
    {
        internal static LevelEvent CopyRelative(LevelEvent source, int floor, int lastFloor)
        {
            LevelEvent copy = source.Copy();
            RewriteReferences(copy, tile => tile.Item2 == TileRelativeTo.ThisTile ? tile
                : Tuple.Create(Resolve(tile, floor, lastFloor) - floor, TileRelativeTo.ThisTile));
            return copy;
        }

        internal static List<LevelEvent> Transform(IEnumerable<LevelEvent> events, PatternPasteTransform transform)
        {
            return events.Select(source =>
            {
                LevelEvent copy = source.Copy();
                bool tileDecoration = (copy.IsDecoration || (copy.eventType == LevelEventType.MoveDecorations
                    && copy.disabled.TryGetValue("relativeTo", out bool disabled) && !disabled))
                    && copy.TryGet<DecPlacementType>("relativeTo", out var placement) && placement == DecPlacementType.Tile;
                bool spatialOffset = tileDecoration || copy.eventType == LevelEventType.PositionTrack
                    || copy.eventType == LevelEventType.MoveTrack;
                if (spatialOffset && !transform.IsIdentity && copy.TryGet<Vector2>("positionOffset", out var offset))
                {
                    Vector2 placed = transform.ApplyOffset(offset);
                    if (!float.IsNaN(placed.x) || !float.IsNaN(placed.y))
                    {
                        copy["positionOffset"] = placed;
                    }
                }
                return copy;
            }).ToList();
        }

        internal static void Remap(LevelEvent ev, int lastFloor, int newLastFloor, Func<int, int> map)
        {
            int newFloor = map(ev.floor);
            RewriteReferences(ev, tile =>
            {
                int target = map(Resolve(tile, ev.floor, lastFloor));
                switch (tile.Item2)
                {
                    case TileRelativeTo.Start: return Tuple.Create(target, tile.Item2);
                    case TileRelativeTo.End: return Tuple.Create(target - newLastFloor, tile.Item2);
                    default: return Tuple.Create(target - newFloor, TileRelativeTo.ThisTile);
                }
            });
        }

        private static int Resolve(Tuple<int, TileRelativeTo> tile, int floor, int lastFloor)
        {
            long target = (long)tile.Item1 + (tile.Item2 == TileRelativeTo.Start ? 0
                : tile.Item2 == TileRelativeTo.End ? lastFloor : floor);
            return (int)Math.Max(0L, Math.Min(lastFloor, target));
        }

        private static void RewriteReferences(LevelEvent ev, Func<Tuple<int, TileRelativeTo>, Tuple<int, TileRelativeTo>> map)
        {
            var properties = ev.info?.propertiesInfo;
            if (properties == null)
            {
                return;
            }
            foreach (var property in properties)
            {
                if (property.Value.type == PropertyType.Tile && ev.TryGet<Tuple<int, TileRelativeTo>>(property.Key, out var tile)
                    && tile != null)
                {
                    ev[property.Key] = map(tile);
                }
            }
        }
    }

    [HarmonyPatch(typeof(scnEditor), "CopyOfFloor")]
    internal static class CaptureRelativeEventReferencesPatch
    {
        private static void Postfix(scnEditor __instance, scrFloor floor, ref scnEditor.FloorData __result)
        {
            int last = __instance.floors.Count - 1;
            __result.levelEventData = __result.levelEventData.Select(ev => PatternEventPlacement.CopyRelative(ev, floor.seqID, last)).ToList();
            __result.attachedDecorations = __result.attachedDecorations.Select(ev => PatternEventPlacement.CopyRelative(ev, floor.seqID, last)).ToList();
        }
    }

    [HarmonyPatch(typeof(scnEditor), "OffsetFloorIDsInEvents")]
    internal static class RemapExistingEventReferencesOnPastePatch
    {
        private static void Prefix(scnEditor __instance, int startFloorID, int offset)
        {
            if (!PatternPasteFeature.AllowBackwardPaste || offset <= 0)
            {
                return;
            }
            int last = __instance.floors.Count - 1;
            foreach (LevelEvent ev in __instance.events.Concat(__instance.decorations))
            {
                PatternEventPlacement.Remap(ev, last, last + offset, id => id > startFloorID ? id + offset : id);
            }
        }
    }
}
