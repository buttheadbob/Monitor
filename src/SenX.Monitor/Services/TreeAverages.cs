using SenX.Monitor.Contracts;

namespace SenX.Monitor.Services;

/// <summary>
/// The Tree's figures over a range: each part's average ms per frame, and the frame each is a share of. Quasar's Tree tab
/// and Torch's both use this, so the two always read the same.
/// </summary>
public static class TreeAverages
{
    /// <summary>
    /// Each part's average ms per frame over the points, indexed by tree id as in <see cref="TreeShape.All"/> (index 0 is
    /// unused), and the frame each is a share of. A part is NaN where nothing measured it. An Advanced part averages
    /// over the points that measured it, and so does its frame, so its share compares like with like. One inside another
    /// Advanced part, as Waiting for a core is inside Not running, is measured on fewer points still, so it's taken as its
    /// share of its parent on the points that measured both, of its parent's average: it's then never more than its
    /// parent, and the parent's Self is what's left. Every other part averages over all the points, and is a share of the
    /// frame over all of them.
    /// </summary>
    public static (double[] Totals, double[] FrameOf) Average(List<HistoryPoint> points)
    {
        int count = TreeShape.All.Length + 1;
        var totals = new double[count];
        var frameOf = new double[count];
        var measured = new int[count];
        var parentOver = new double[count];
        var parents = new int[count];

        foreach (TreeNode node in TreeShape.All)
            parents[node.Id] = node.Parent;

        foreach (HistoryPoint point in points)
        {
            float frame = ScopeOf(point, TreeShape.Frame);

            for (int id = 1; id < count; id++)
            {
                float value = ScopeOf(point, id);
                bool underAdvanced = TreeShape.IsAdvanced(id) && TreeShape.IsAdvanced(parents[id]);

                if (float.IsNaN(value) || (underAdvanced && float.IsNaN(ScopeOf(point, parents[id]))))
                    continue;

                totals[id] += value;
                measured[id]++;

                if (!float.IsNaN(frame))
                    frameOf[id] += frame;

                if (underAdvanced)
                    parentOver[id] += ScopeOf(point, parents[id]);
            }
        }

        // Parents come before the parts inside them, so a parent's average is ready when its parts need it.
        for (int id = 1; id < count; id++)
        {
            if (!TreeShape.IsAdvanced(id))
            {
                totals[id] = measured[id] > 0 ? totals[id] / points.Count : 0d;
                continue;
            }

            if (measured[id] == 0)
            {
                totals[id] = double.NaN;
                frameOf[id] = double.NaN;
                continue;
            }

            int parent = parents[id];

            if (TreeShape.IsAdvanced(parent) && !double.IsNaN(totals[parent]) && parentOver[id] > 0d)
            {
                totals[id] = totals[parent] * Math.Min(totals[id] / parentOver[id], 1d);
                frameOf[id] = frameOf[parent];
            }
            else
            {
                totals[id] /= measured[id];
                frameOf[id] /= measured[id];
            }
        }

        for (int id = 1; id < count; id++)
        {
            if (!TreeShape.IsAdvanced(id))
                frameOf[id] = totals[TreeShape.Frame];
        }

        return (totals, frameOf);
    }

    /// <summary>A part's share of its frame, in percent, or 0 when that frame is nothing.</summary>
    public static double Share(double total, double frame) => frame > 0d ? total / frame * 100d : 0d;

    // A point from before a part existed has a shorter list. An Advanced part it doesn't have wasn't measured then, the
    // same as the charts draw a gap for it; any other part it doesn't have counts as nothing.
    private static float ScopeOf(HistoryPoint point, int id)
    {
        if (id < point.Scopes.Length)
            return point.Scopes[id];

        return TreeShape.IsAdvanced(id) ? float.NaN : 0f;
    }
}
