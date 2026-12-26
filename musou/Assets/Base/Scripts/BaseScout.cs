using System;
using System.Collections.Generic;

namespace Musou
{
    /// <summary>Что знает Картограф на базе: на каких островах ещё остался ток и сколько. На вылазке за него говорит RunHud.</summary>
    public static class BaseScout
    {
        /// <summary>Острова, где есть непустые источники, богатые первыми.</summary>
        public static List<(string isle, int left)> Left(BaseStore store)
        {
            var sums = new Dictionary<Type, int>();
            foreach (ShoreSources.Row row in ShoreSources.All)
                if (!store.IsSpent(row.Name)) sums[row.Isle] = (sums.TryGetValue(row.Isle, out int sum) ? sum : 0) + row.Amount;
            var left = new List<(string isle, int left)>();
            foreach (KeyValuePair<Type, int> each in sums) left.Add((((ShorePiece)Activator.CreateInstance(each.Key)).Name, each.Value));
            left.Sort((a, b) => b.left.CompareTo(a.left));
            return left;
        }
    }
}
