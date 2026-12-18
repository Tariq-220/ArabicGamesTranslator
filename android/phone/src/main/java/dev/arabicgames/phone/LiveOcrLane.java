// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import java.util.ArrayDeque;
import java.util.concurrent.atomic.AtomicBoolean;
import java.util.function.Consumer;

/** Admit one live ML Kit request at a time; prioritize dialogue without starving cards. */
final class LiveOcrLane {
 private final ArrayDeque<Consumer<Runnable>> dialogue=new ArrayDeque<>(), areas=new ArrayDeque<>();
 private boolean running;
 private int dialogueBurst;

 void offer(boolean subtitle,Consumer<Runnable> start){
  Consumer<Runnable> next;
  synchronized(this){
   (subtitle?dialogue:areas).addLast(start);
   next=take();
  }
  run(next);
 }

 private Consumer<Runnable> take(){
  if(running)return null;
  boolean subtitle=!dialogue.isEmpty()&&(areas.isEmpty()||dialogueBurst<2);
  Consumer<Runnable> next=(subtitle?dialogue:areas).pollFirst();
  if(next!=null){
   running=true;
   dialogueBurst=subtitle?Math.min(2,dialogueBurst+1):0;
  }else dialogueBurst=0;
  return next;
 }

 private void run(Consumer<Runnable> next){
  if(next==null)return;
  AtomicBoolean finished=new AtomicBoolean();
  Runnable done=()->{
   if(!finished.compareAndSet(false,true))return;
   Consumer<Runnable> following;
   synchronized(this){
    running=false;
    following=take();
   }
   run(following);
  };
  try{next.accept(done);}catch(RuntimeException e){done.run();throw e;}
 }
}
