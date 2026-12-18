// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import android.app.Activity;
import android.content.Context;
import android.graphics.Bitmap;
import android.os.SystemClock;
import android.view.View;
import android.widget.AdapterView;
import android.widget.ArrayAdapter;
import android.widget.LinearLayout;
import android.widget.Spinner;
import com.google.android.gms.tasks.Task;
import com.google.android.gms.tasks.Tasks;
import com.google.android.gms.tasks.TaskCompletionSource;
import com.google.mlkit.vision.common.InputImage;
import com.google.mlkit.vision.text.Text;
import com.google.mlkit.vision.text.TextRecognizer;
import org.json.JSONException;
import org.json.JSONObject;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.ScheduledThreadPoolExecutor;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicBoolean;
import java.util.function.Supplier;

final class OcrReaders {
    private static final ExecutorService WORKER = Executors.newSingleThreadExecutor(task -> {
        Thread thread = new Thread(task, "paddle-ocr");
        thread.setDaemon(true);
        return thread;
    });
    // A session is created only when a card actually requests PaddleOCR.
    private static PaddleTextReader reader;
    private static volatile boolean unavailable;
    private static volatile long retryAfter;

    static boolean paddle(JSONObject card) { return "paddle".equals(card.optString("ocrReader")); }

    private static final LiveOcrLane LIVE_ML = new LiveOcrLane();
    private static final AtomicBoolean paddleRunning = new AtomicBoolean();
    private static final ScheduledThreadPoolExecutor deadlines = new ScheduledThreadPoolExecutor(1, work -> {
        Thread thread = new Thread(work,"ocr-deadline");
        thread.setDaemon(true);
        return thread;
    });
    static { deadlines.setRemoveOnCancelPolicy(true); }

    static boolean paddleAvailable(Context context){
        return !unavailable && SystemClock.elapsedRealtime() >= retryAfter
                && ReadingOptions.thermalStatus(context) < android.os.PowerManager.THERMAL_STATUS_MODERATE;
    }

    static Task<Text> read(Context context, String id, boolean usePaddle, TextRecognizer ml, Bitmap frame) {
        return read(context,id,usePaddle,ml,frame,true);
    }

    static Task<Text> read(Context context,String id,boolean usePaddle,TextRecognizer ml,Bitmap frame,boolean allowPaddle){
        long start = SystemClock.elapsedRealtime();
        if (!usePaddle || !allowPaddle || !paddleAvailable(context)
                || !paddleRunning.compareAndSet(false,true))
            return mlRead(id,ml,frame,start,usePaddle);

        Bitmap owned;
        try { owned=frame.copy(Bitmap.Config.ARGB_8888,false); }
        catch (RuntimeException failure) { owned=null; }
        if(owned==null){paddleRunning.set(false);return mlRead(id,ml,frame,start,true);}

        Bitmap image=owned;
        AtomicBoolean expired=new AtomicBoolean();
        Task<Text> attempt=Tasks.call(WORKER,()->{
            try {
                if(reader==null){
                    try { reader=new PaddleTextReader(context.getApplicationContext()); }
                    catch(Exception | LinkageError failure){
                        unavailable=true;
                        throw new IllegalStateException("PaddleOCR initialization failed",failure);
                    }
                }
                return reader.read(image,expired::get);
            } catch(Exception | LinkageError failure) {
                retryAfter=SystemClock.elapsedRealtime()+4500;
                throw new IllegalStateException("PaddleOCR reading failed",failure);
            } finally {image.recycle();paddleRunning.set(false);}
        });
        return withDeadline(attempt,850,()->mlRead(id,ml,frame,start,true),()->{
            expired.set(true);
            retryAfter=SystemClock.elapsedRealtime()+4500;
            PipelineLog.event(id,"ocr_fallback","تجاوز PaddleOCR مهلة القراءة المباشرة","");
        },()->CardDiagnostics.reader(id,"PaddleOCR","PaddleOCR",SystemClock.elapsedRealtime()-start));
    }

    static <T> Task<T> withDeadline(Task<T> attempt,long milliseconds,Supplier<Task<T>> fallback,
                                   Runnable timeout,Runnable accepted){
        TaskCompletionSource<T> result=new TaskCompletionSource<>();
        AtomicBoolean decided=new AtomicBoolean();
        Runnable useFallback=()->{
            try {
                fallback.get().addOnCompleteListener(Runnable::run,other->{
                    if(other.isSuccessful())result.trySetResult(other.getResult());
                    else result.trySetException(other.getException()!=null?other.getException():
                            new IllegalStateException("Fallback OCR cancelled"));
                });
            } catch(RuntimeException failure){result.trySetException(failure);}
        };
        var timer=deadlines.schedule(()->{
            if(!decided.compareAndSet(false,true))return;
            timeout.run();
            useFallback.run();
        },milliseconds,TimeUnit.MILLISECONDS);
        attempt.addOnCompleteListener(Runnable::run,done->{
            if(!decided.compareAndSet(false,true))return;
            timer.cancel(false);
            if(done.isSuccessful()){accepted.run();result.trySetResult(done.getResult());}
            else useFallback.run();
        });
        return result.getTask();
    }

    private static Task<Text> mlRead(String id, TextRecognizer ml, Bitmap frame, long start, boolean fallback) {
        TaskCompletionSource<Text> result=new TaskCompletionSource<>();
        long requestedAt=SystemClock.elapsedRealtime();
        LIVE_ML.offer("dialogue".equals(id),release->{
            long dispatchedAt=SystemClock.elapsedRealtime();
            try{
                ml.process(InputImage.fromBitmap(frame,0)).addOnCompleteListener(Runnable::run,task->{
                    long ended=SystemClock.elapsedRealtime();
                    // This includes a rejected/expired Paddle attempt, while the detailed
                    // fields distinguish admission wait from actual ML Kit execution.
                    CardDiagnostics.reader(id,"ML Kit",fallback?"PaddleOCR":"ML Kit",ended-start);
                    try{
                        if(task.isSuccessful())result.trySetResult(task.getResult());
                        else result.trySetException(task.getException()!=null?task.getException():
                                new IllegalStateException("ML Kit OCR cancelled"));
                    }finally{release.run();}
                    if("dialogue".equals(id)&&ended-start>=400){
                        try{
                            PipelineLog.event(id,"ocr_timing","تفاصيل وقت قارئ الحوار","","",new JSONObject()
                                    .put("ocr_queue_ms",dispatchedAt-requestedAt)
                                    .put("ocr_run_ms",ended-dispatchedAt)
                                    .put("ocr_prior_ms",requestedAt-start)
                                    .put("ocr_reader","ML Kit"));
                        }catch(JSONException ignored){}
                    }
                });
            }catch(RuntimeException error){release.run();result.trySetException(error);}
        });
        return result.getTask();
    }

    static void picker(Activity activity, LinearLayout parent, JSONObject card, Runnable save) {
        parent.addView(Ui.text(activity, "قارئ النص لهذه البطاقة", 15));
        Spinner spinner = new Spinner(activity);
        spinner.setContentDescription("قارئ النص لهذه البطاقة");
        spinner.setAdapter(new ArrayAdapter<>(activity, android.R.layout.simple_spinner_dropdown_item,
                new String[]{"قارئ الهاتف (ML Kit)", "PaddleOCR · ينتقل مؤقتًا إلى ML Kit عند التأخر"}));
        spinner.setSelection(paddle(card) ? 1 : 0);
        spinner.setOnItemSelectedListener(new AdapterView.OnItemSelectedListener() {
            @Override public void onNothingSelected(AdapterView<?> view) {}

            @Override public void onItemSelected(AdapterView<?> view, View row, int position, long id) {
                boolean selected = position == 1;
                if (selected == paddle(card)) return;
                try {
                    card.put("ocrReader", selected ? "paddle" : "mlkit");
                    save.run();
                } catch (JSONException ignored) {}
            }
        });
        parent.addView(spinner);
    }
}
