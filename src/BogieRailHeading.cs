using DV.PointSet;
using UnityEngine;

namespace DadsToolbox.BogieVisuals
{
    // The game's rail guide is a chain of straight pieces about 2 m long. A bogie
    // holds one heading along each piece, then turns within about half a metre.
    // This averages the guide over 2 m either side, which spans one whole piece.
    // Centred on the bogie, so there is no lag and no history to reset.
    // Reads the guide only; the game's traveller is never moved.
    internal static class BogieRailHeading
    {
        const int Taps = 8;
        const float Spacing = 0.25f;
        static readonly float[] Weights = MakeWeights();

        static float[] MakeWeights()
        {
            var weights = new float[Taps];
            for (int i = 0; i < Taps; i++) weights[i] = 0.5f + 0.5f * Mathf.Cos(Mathf.PI * i / Taps);
            return weights;
        }

        // The next piece of track beyond one end, looked up once per evaluation.
        struct End
        {
            public bool looked;
            public EquiPointSet.Point[] points;
            public bool atStart;
            public float sign;
        }

        public static bool TryGet(Bogie bogie, Vector3 displayedPosition, out Quaternion rotation)
        {
            rotation = Quaternion.identity;
            var traveller = bogie.traveller;
            if (traveller == null || traveller.pointSet == null || !bogie.track) return false;
            var points = traveller.pointSet.points;
            int index = traveller.curPoint.index;
            if (points == null || points.Length < 2 || index < 0 || index >= points.Length - 1) return false;

            // Where the drawn bogie is along the rail, which is up to one physics
            // step away from the traveller.
            var fromTraveller = displayedPosition - ((Vector3)traveller.worldPosition + WorldMover.currentMove);
            double span = traveller.Span + Vector3.Dot(fromTraveller, traveller.worldForward.normalized);

            End before = default(End), after = default(End);
            Vector3 forward, up;
            if (!Sample(bogie.track, points, index, span, ref before, ref after, out forward, out up)) return false;
            for (int i = 1; i < Taps; i++)
            {
                Vector3 aheadForward, aheadUp, behindForward, behindUp;
                // Always add pairs, so a dead end narrows the average evenly
                // instead of dragging the heading to one side.
                if (!Sample(bogie.track, points, index, span + i * Spacing, ref before, ref after, out aheadForward, out aheadUp) ||
                    !Sample(bogie.track, points, index, span - i * Spacing, ref before, ref after, out behindForward, out behindUp)) break;
                forward += (aheadForward + behindForward) * Weights[i];
                up += (aheadUp + behindUp) * Weights[i];
            }
            forward *= bogie.TrackDirectionSign;
            if (!(forward.sqrMagnitude > 0.0001f) || !(up.sqrMagnitude > 0.0001f)) return false;
            rotation = Quaternion.LookRotation(forward, up);
            return true;
        }

        static bool Sample(RailTrack track, EquiPointSet.Point[] points, int index, double span,
            ref End before, ref End after, out Vector3 forward, out Vector3 up)
        {
            forward = up = Vector3.zero;
            var last = points[points.Length - 1];
            if (span >= 0 && span <= last.span) return Read(points, index, span, 1f, out forward, out up);
            bool start = span < 0;
            var end = start ? before : after;
            if (!end.looked)
            {
                end.looked = true;
                var branch = Next(track, start);
                var next = branch == null || !branch.track ? null : branch.track.GetKinkedPointSet();
                if (next != null && next.points != null && next.points.Length > 1)
                {
                    end.points = next.points;
                    end.atStart = branch.first;
                    // Same rule as Bogie.UpdatePointSetTraveller.
                    end.sign = start != branch.first ? 1f : -1f;
                }
                if (start) before = end; else after = end;
            }
            if (end.points == null) return false;
            double beyond = start ? -span : span - last.span;
            var far = end.points[end.points.Length - 1];
            double nextSpan = end.atStart ? beyond : far.span - beyond;
            if (nextSpan < 0 || nextSpan > far.span) return false;
            return Read(end.points, end.atStart ? 0 : end.points.Length - 2, nextSpan, end.sign, out forward, out up);
        }

        // What RailTrack.GetInBranch/GetOutBranch return, without their new object
        // and error line on every call.
        static Junction.Branch Next(RailTrack track, bool start)
        {
            var junction = start ? track.inJunction : track.outJunction;
            if (!junction) return start ? track.inBranch : track.outBranch;
            if (junction.inBranch == null || junction.outBranches == null) return null;
            if (junction.inBranch.track != track || junction.inBranch.first != start) return junction.inBranch;
            int selected = junction.selectedBranch;
            return selected >= 0 && selected < junction.outBranches.Count ? junction.outBranches[selected] : null;
        }

        static bool Read(EquiPointSet.Point[] points, int index, double span, float sign, out Vector3 forward, out Vector3 up)
        {
            while (index > 0 && span < points[index].span) index--;
            while (index < points.Length - 2 && span > points[index + 1].span) index++;
            double length = points[index].spanToNextPoint;
            float t = length > 0 ? Mathf.Clamp01((float)((span - points[index].span) / length)) : 0f;
            forward = Vector3.Lerp(points[index].forward, points[index + 1].forward, t).normalized * sign;
            up = Vector3.Lerp(points[index].up, points[index + 1].up, t).normalized;
            return true;
        }
    }
}
