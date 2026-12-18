// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import java.io.File;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.nio.file.StandardCopyOption;
import java.nio.file.StandardOpenOption;
import java.util.LinkedHashMap;
import java.util.Map;
import java.util.concurrent.Executor;
import java.util.regex.Pattern;
import org.json.JSONArray;
import org.json.JSONException;

/** Private translation cache. Entries are independent of the reviewed corrections. */
final class DialogueMemory {
    private static final int MAX_ENTRIES = 12_000;
    private static final int COMPACT_BYTES = 4_000_000;
    private static final Pattern SPACE = Pattern.compile("\\s+");
    private final Map<String, String> entries = new LinkedHashMap<>();
    private final File file;
    private final Executor writer;
    private boolean repairNeeded; // only touched by the serial writer

    DialogueMemory(File file, Executor writer) {
        this.file = file;
        this.writer = writer;
        try (var input = Files.newBufferedReader(file.toPath(), StandardCharsets.UTF_8)) {
            for (String line; (line = input.readLine()) != null;) {
                try {
                    JSONArray pair = new JSONArray(line);
                    String key = pair.getString(0);
                    if (pair.isNull(1)) entries.remove(key);
                    else store(key, pair.getString(1));
                } catch (JSONException ignored) {
                    // A partially written record does not invalidate previous entries.
                }
            }
        } catch (IOException ignored) {}
    }

    static boolean isDeepL(String origin) {
        return "DeepL".equals(origin) || origin.startsWith("DeepL / ");
    }

    synchronized String get(String game, String source) {
        return entries.get(key(game, source));
    }

    synchronized String getWithTerminalPunctuation(String game, String source) {
        String exact = get(game, source);
        if (exact != null) return exact;
        String trimmed = source.trim();
        if (trimmed.isEmpty()) return null;
        if (trimmed.endsWith("?")) {
            String straight = get(game, trimmed.replace('’', '\''));
            String curly = get(game, trimmed.replace('\'', '’'));
            return straight == null ? curly : curly == null || straight.equals(curly) ? straight : null;
        }
        String stem = trimmed.replaceFirst("[.!…]+$", "");
        if (stem.isEmpty() || stem.endsWith("?")) return null;
        String candidate = null;
        for (String version : new String[]{stem, stem.replace('’', '\''), stem.replace('\'', '’')}) {
            for (String spelling : new String[]{version, version + ".", version + "!", version + "...", version + "…"}) {
                String found = get(game, spelling);
                if (found == null) continue;
                if (candidate != null && !candidate.equals(found)) return null;
                candidate = found;
            }
        }
        return candidate;
    }

    synchronized void remember(String game, String source, String arabic) {
        if (game.trim().isEmpty() || source.trim().isEmpty() || source.length() > 1200 || arabic.length() > 1800) return;
        String key = key(game, source);
        if (arabic.equals(entries.get(key))) return;
        store(key, arabic);
        writer.execute(() -> append(key, arabic));
    }

    synchronized boolean rememberIfAbsent(String game,String source,String arabic) {
        if(entries.containsKey(key(game,source)))return false;
        remember(game,source,arabic);
        return entries.containsKey(key(game,source));
    }

    void checkpoint() {
        writer.execute(()->{
            if(!repairNeeded&&file.length()<=COMPACT_BYTES*3/4)return;
            try { compact(); repairNeeded=false; } catch(IOException ignored) {repairNeeded=true;}
        });
    }

    void persist(Runnable onSaved) {
        writer.execute(() -> {
            try {
                compact();
                repairNeeded=false;
                onSaved.run();
            } catch (IOException ignored) {
                repairNeeded=true;
                // Leave the import marker unset so the next launch can retry.
            }
        });
    }

    synchronized void forget(String game, String source, String arabic) {
        String key = key(game, source);
        if (!arabic.equals(entries.get(key))) return;
        entries.remove(key);
        writer.execute(() -> append(key, null));
    }

    synchronized void clear() {
        entries.clear();
        writer.execute(() -> {
            try {
                Files.deleteIfExists(file.toPath());
                repairNeeded=false;
            } catch (IOException ignored) {repairNeeded=true;}
        });
    }

    private void store(String key, String text) {
        entries.remove(key);
        entries.put(key, text);
        while (entries.size() > MAX_ENTRIES) entries.remove(entries.keySet().iterator().next());
    }

    private static String key(String game, String source) {
        return GameNames.key(game) + "\u0000" + SPACE.matcher(source.trim()).replaceAll(" ");
    }

    private static String record(String key, String text) {
        return new JSONArray().put(key).put(text == null ? org.json.JSONObject.NULL : text) + "\n";
    }

    private void append(String key, String text) {
        try {
            if(repairNeeded){compact();repairNeeded=false;return;}
            Files.write(file.toPath(), record(key, text).getBytes(StandardCharsets.UTF_8),
                    StandardOpenOption.CREATE, StandardOpenOption.APPEND);
            if (file.length() > COMPACT_BYTES) compact();
        } catch (IOException ignored) {repairNeeded=true;}
    }

    private void compact() throws IOException {
        Map<String, String> snapshot;
        synchronized (this) {
            snapshot = new LinkedHashMap<>(entries);
        }
        // Keep the newest entries within three quarters of the journal budget.
        var recent = new java.util.ArrayDeque<byte[]>();
        int bytes = 0;
        for (var entry : snapshot.entrySet()) {
            byte[] line = record(entry.getKey(), entry.getValue()).getBytes(StandardCharsets.UTF_8);
            recent.addLast(line);
            bytes += line.length;
            while (bytes > COMPACT_BYTES * 3 / 4) bytes -= recent.removeFirst().length;
        }
        File temp = new File(file.getPath() + ".tmp");
        try (var out = new java.io.BufferedOutputStream(Files.newOutputStream(temp.toPath()))) {
            for (byte[] line : recent) out.write(line);
        }
        Files.move(temp.toPath(), file.toPath(), StandardCopyOption.REPLACE_EXISTING);
    }
}
