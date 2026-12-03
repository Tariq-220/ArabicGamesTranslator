// SPDX-License-Identifier: AGPL-3.0-only
namespace GameTranslator.Core;
public sealed record ReplayEntry<T>(long At,int Bytes,T Value);
/// <summary>Bounded rolling history. Caller owns synchronization and disposal of evicted entries.</summary>
public sealed class ReplayBuffer<T>(int seconds=120,long maxBytes=512L*1024*1024)
{
 private readonly Queue<ReplayEntry<T>> entries=new();public long Bytes{get;private set;}
 public event Action<T>? Evicted;
 public void Add(long at,int bytes,T value){if(bytes<0)throw new ArgumentOutOfRangeException(nameof(bytes));entries.Enqueue(new(at,bytes,value));Bytes+=bytes;while(entries.Count>0&&(entries.Peek().At<at-seconds*1000||Bytes>maxBytes)){var old=entries.Dequeue();Bytes-=old.Bytes;Evicted?.Invoke(old.Value);}}
 public ReplayEntry<T>[] Snapshot(long now,int seconds)=>entries.Where(e=>e.At>=now-Math.Clamp(seconds,1,120)*1000&&e.At<=now).ToArray();
 public void Clear(){while(entries.TryDequeue(out var old))Evicted?.Invoke(old.Value);Bytes=0;}
 public double Seconds(long now)=>entries.Count==0?0:Math.Min(120,Math.Max(0,(now-entries.Peek().At)/1000d));
}
