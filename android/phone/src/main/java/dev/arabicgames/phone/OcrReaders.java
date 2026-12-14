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
import com.google.mlkit.vision.common.InputImage;
import com.google.mlkit.vision.text.Text;
import com.google.mlkit.vision.text.TextRecognizer;
import org.json.JSONException;
import org.json.JSONObject;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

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

    static Task<Text> read(Context context, String id, boolean usePaddle, TextRecognizer ml, Bitmap frame) {
        long start = SystemClock.elapsedRealtime();
        if (!usePaddle || unavailable || start < retryAfter) return mlRead(id, ml, frame, start, usePaddle);
        return Tasks.call(WORKER, () -> {
            if (unavailable) throw new IllegalStateException("PaddleOCR unavailable");
            if (reader == null) {
                try {
                    reader = new PaddleTextReader(context.getApplicationContext());
                } catch (Exception | LinkageError failure) {
                    unavailable = true;
                    throw new IllegalStateException("PaddleOCR could not initialize", failure);
                }
            }
            try {
                return reader.read(frame);
            } catch (Exception | LinkageError failure) {
                retryAfter = SystemClock.elapsedRealtime() + 2000;
                throw new IllegalStateException("PaddleOCR could not read the frame", failure);
            }
        }).continueWithTask(Runnable::run, task -> {
            if (!task.isSuccessful()) return mlRead(id, ml, frame, SystemClock.elapsedRealtime(), true);
            CardDiagnostics.reader(id, "PaddleOCR", "PaddleOCR", SystemClock.elapsedRealtime() - start);
            return task;
        });
    }

    static Task<Text> readLiveCard(String id, boolean requestedPaddle, TextRecognizer ml, Bitmap frame) {
        return mlRead(id, ml, frame, SystemClock.elapsedRealtime(), requestedPaddle);
    }

    private static Task<Text> mlRead(String id, TextRecognizer ml, Bitmap frame, long start, boolean fallback) {
        return ml.process(InputImage.fromBitmap(frame, 0)).continueWith(Runnable::run, task -> {
            CardDiagnostics.reader(id, "ML Kit", fallback ? "PaddleOCR" : "ML Kit",
                    SystemClock.elapsedRealtime() - start);
            return task.getResult();
        });
    }

    static void picker(Activity activity, LinearLayout parent, JSONObject card, Runnable save) {
        parent.addView(Ui.text(activity, "قارئ النص لهذه البطاقة", 15));
        Spinner spinner = new Spinner(activity);
        spinner.setContentDescription("قارئ النص لهذه البطاقة");
        spinner.setAdapter(new ArrayAdapter<>(activity, android.R.layout.simple_spinner_dropdown_item,
                new String[]{"قارئ الهاتف (ML Kit)", "PaddleOCR · تجريبي؛ تستخدم بطاقات البث ML Kit"}));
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
