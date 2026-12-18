// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import java.util.concurrent.PriorityBlockingQueue;
import java.util.concurrent.ThreadPoolExecutor;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicLong;

/** Keep a single native model invocation, but run queued live dialogue before queued cards. */
final class DialogueInferenceLane extends ThreadPoolExecutor {
 private final AtomicLong sequence=new AtomicLong();
 DialogueInferenceLane(){super(1,1,0,TimeUnit.MILLISECONDS,new PriorityBlockingQueue<>());}
 @Override public void execute(Runnable task){enqueue(task,false);}
 void executeArea(Runnable task){enqueue(task,true);}
 private void enqueue(Runnable task,boolean area){
  super.execute(new Work(java.util.Objects.requireNonNull(task),area,sequence.getAndIncrement()));
 }
 private static final class Work implements Runnable,Comparable<Work>{
  private final Runnable task;private final boolean area;private final long order;
  Work(Runnable task,boolean area,long order){this.task=task;this.area=area;this.order=order;}
  @Override public void run(){task.run();}
  @Override public int compareTo(Work other){
   int priority=Boolean.compare(area,other.area);
   return priority!=0?priority:Long.compare(order,other.order);
  }
 }
}
