using System.Globalization;

namespace Pelican4Ever.Core.Players;

public static class NeighborLabel
{
    public static bool Visible(long local, long other, bool sameMap, bool onScreen, bool hidden, bool inEvent)
        => local != other && sameMap && onScreen && !hidden && !inEvent;

    public static string Shorten(string name)
    {
        const int limit = 18;
        if (name.Length <= limit)
            return name;
        int[] starts = StringInfo.ParseCombiningCharacters(name);
        return starts.Length <= limit ? name : name[..starts[limit - 1]] + "…";
    }
}
