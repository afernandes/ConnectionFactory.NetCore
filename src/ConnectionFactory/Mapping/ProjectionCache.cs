using System.Data;

namespace ConnectionFactory;

internal sealed class ProjectionCache<T>(TypeConverters? converters)
{
    private readonly List<ProjectionPlan<T>> _plans = [];
    private ProjectionPlan<T>? _last;

    internal Func<IDataRecord, T> For(IDataRecord reader, bool strict)
    {
        var plan = Volatile.Read(ref _last);
        if (plan?.Matches(reader, strict) == true) return plan.Read;

        lock (_plans)
        {
            plan = null;
            foreach (var candidate in _plans)
            {
                if (!candidate.Matches(reader, strict)) continue;
                plan = candidate;
                break;
            }
            if (plan == null)
            {
                plan = new ProjectionPlan<T>(reader, strict, RowMaterializer<T>.Create(reader, strict, converters));
                // FIFO continually evicts the next shape in cyclic workloads just beyond capacity.
                if (_plans.Count < 32)
                    _plans.Add(plan);
                else
                    _plans[Random.Shared.Next(_plans.Count)] = plan;
            }

            Volatile.Write(ref _last, plan);
            return plan.Read;
        }
    }
}
