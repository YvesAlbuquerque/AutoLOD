using System;

namespace Unity.AutoLOD
{
    internal enum DurableBatchStatus { Running, Completed, Cancelled, Failed }

    internal sealed class DurablePrefabBatchOutcome
    {
        internal DurableBatchStatus Status = DurableBatchStatus.Running;
        internal int Requested, Attempted, Saved;
        internal int? CancelBoundary;
        internal bool ProgressCleared;
    }
    internal static class DurablePrefabBatchRunner
    {
        internal static void Run<T>(Func<T[]> getItems, Func<T,int,int,bool> shouldCancel,
            Action<T> save, Action clearProgress, out DurablePrefabBatchOutcome outcome)
        {
            outcome = new DurablePrefabBatchOutcome();
            try
            {
                var items = getItems();
                outcome.Requested = items.Length;
                for (int i = 0; i < items.Length; i++)
                {
                    if (shouldCancel(items[i], i, items.Length))
                    {
                        outcome.CancelBoundary = i;
                        outcome.Status = DurableBatchStatus.Cancelled;
                        return;
                    }
                    outcome.Attempted++;
                    save(items[i]);
                    outcome.Saved++;
                }
                outcome.Status = DurableBatchStatus.Completed;
            }
            catch { outcome.Status = DurableBatchStatus.Failed; throw; }
            finally
            {
                try { clearProgress(); outcome.ProgressCleared = true; }
                catch { outcome.Status = DurableBatchStatus.Failed; throw; }
            }
        }
    }
}
