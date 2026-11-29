using System;
using System.Collections.Generic;
using ADOFAI;
using UnityEngine;

namespace Angle
{
    [Serializable]
    internal sealed class NoteTrackAppearance
    {
        public TrackStyle style;
        public TrackColorType colorType;
        public string primaryColor;
        public string secondaryColor;
        public bool outline;
        public float glow = 1f;

        internal static NoteTrackAppearance Capture(scrFloor floor)
        {
            if (floor == null || floor.changeTrack == null)
            {
                return null;
            }
            return new NoteTrackAppearance
            {
                style = floor.initialTrackStyle,
                colorType = floor.changeTrack.colorType,
                primaryColor = ColorUtility.ToHtmlStringRGBA(floor.changeTrack.color1),
                secondaryColor = ColorUtility.ToHtmlStringRGBA(floor.changeTrack.color2),
                outline = floor.outline,
                glow = floor.glowMultiplier
            };
        }

        internal static IEnumerable<NoteTrackAppearance> ForThumbnail(NotePatternFile pattern)
        {
            var inherited = new NoteTrackAppearance();
            foreach (NoteFloorSave saved in pattern.floors)
            {
                if (saved.appearance != null)
                {
                    inherited = saved.appearance;
                    yield return inherited;
                    continue;
                }
                var effective = (NoteTrackAppearance)inherited.MemberwiseClone();
                foreach (LevelEvent ev in NoteSaveFeature.DecodeEvents(saved.levelEventData))
                {
                    if (!ev.active || (ev.eventType != LevelEventType.ColorTrack && ev.eventType != LevelEventType.ChangeTrack))
                    {
                        continue;
                    }
                    ReadChanges(effective, ev);
                    if (ev.eventType == LevelEventType.ColorTrack || !ev.GetBool("justThisTile"))
                    {
                        inherited = (NoteTrackAppearance)effective.MemberwiseClone();
                    }
                }
                yield return effective;
            }
        }

        private static void ReadChanges(NoteTrackAppearance appearance, LevelEvent ev)
        {
            if (ReadEnabled(ev, "trackStyle", out TrackStyle style)) appearance.style = style;
            if (ReadEnabled(ev, "trackColorType", out TrackColorType type)) appearance.colorType = type;
            if (ReadEnabled(ev, "trackColor", out string primary)) appearance.primaryColor = primary;
            if (ReadEnabled(ev, "secondaryTrackColor", out string secondary)) appearance.secondaryColor = secondary;
            if (ReadEnabled(ev, "floorIconOutlines", out bool outline)) appearance.outline = outline;
            if (ReadEnabled(ev, "trackGlowIntensity", out float glow)) appearance.glow = glow / 100f;
        }

        private static bool ReadEnabled<T>(LevelEvent ev, string key, out T value)
        {
            value = default;
            return !(ev.disabled.TryGetValue(key, out bool disabled) && disabled) && ev.TryGet(key, out value);
        }

        internal void SetPreviewDefaults(LevelData level)
        {
            level.trackSettings["trackStyle"] = style;
            level.trackSettings["trackColorType"] = colorType;
            if (!string.IsNullOrEmpty(primaryColor)) level.trackSettings["trackColor"] = primaryColor;
            if (!string.IsNullOrEmpty(secondaryColor)) level.trackSettings["secondaryTrackColor"] = secondaryColor;
            level.trackSettings["trackGlowIntensity"] = glow * 100f;
        }

        internal void Apply(scrFloor floor, Color shownColor, bool thumbnail)
        {
            Color primary = ParseColor(primaryColor, shownColor);
            Color secondary = ParseColor(secondaryColor, primary);
            floor.outline = outline;
            floor.glowMultiplier = glow;
            floor.SetTrackStyle(style, initial: true);
            if (floor.changeTrack != null)
            {
                floor.changeTrack.colorType = colorType;
                floor.changeTrack.color1 = primary;
                floor.changeTrack.color2 = secondary;
            }
            if (thumbnail)
            {
                switch (colorType)
                {
                    case TrackColorType.Glow:
                        shownColor = Color.Lerp(primary, secondary, 0.5f);
                        break;
                    case TrackColorType.Rainbow:
                        Color.RGBToHSV(primary, out _, out float saturation, out float value);
                        shownColor = Color.HSVToRGB(Mathf.Repeat((floor.seqID - 1) * 0.16f, 1f), saturation, value);
                        break;
                    case TrackColorType.Blink:
                    case TrackColorType.Switch:
                    case TrackColorType.Volume:
                        shownColor = primary;
                        break;
                }
            }
            floor.SetColor(shownColor);
            if (!thumbnail && floor.floorRenderer is FloorMeshRenderer mesh && mesh.floorMesh != null)
            {
                floor.UpdateAngle();
                mesh.floorMesh.UpdateMesh();
            }
        }

        internal static Color ParseColor(string color, Color fallback)
        {
            if (string.IsNullOrEmpty(color)) return fallback;
            string html = color[0] == '#' ? color : "#" + color;
            return ColorUtility.TryParseHtmlString(html, out Color parsed) ? parsed : fallback;
        }
    }
}
