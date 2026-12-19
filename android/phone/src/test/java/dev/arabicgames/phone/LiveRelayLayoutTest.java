// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

import android.content.Context;
import android.content.ContextWrapper;
import android.content.SharedPreferences;
import org.json.JSONArray;
import org.json.JSONObject;
import org.junit.Test;
import org.junit.runner.RunWith;
import org.robolectric.RobolectricTestRunner;
import org.robolectric.RuntimeEnvironment;
import org.robolectric.annotation.Config;
import static org.junit.Assert.*;

@RunWith(RobolectricTestRunner.class)
@Config(sdk=35)
public class LiveRelayLayoutTest {
    @Test public void eachSubtitleUsesOneFreshReadingCardSnapshot() throws Exception {
        Context base=RuntimeEnvironment.getApplication();
        base.getSharedPreferences("reading",0).edit().clear().commit();
        var counting=new CountingContext(base);
        var server=new RelayServer("01234567",counting);
        try {
            JSONObject source=ReadingCards.box(.2,.75,.8,.9);
            JSONObject first=ReadingCards.box(.2,.14,.8,.25);
            ReadingCards.save(base,new JSONArray().put(ReadingCards.card("dialogue","حوار","dialogue",source,first,true)
                .put("fontSize",34)));
            server.subtitle("أول سطر",3000);
            assertEquals(1,counting.cardReads);
            JSONObject firstResult=Status.areaCaptions.get("dialogue");
            assertEquals(34,firstResult.getInt("fontSize"));
            assertEquals(.14,firstResult.getJSONObject("output").getDouble("top"),.001);

            JSONObject second=ReadingCards.box(.3,.55,.85,.75);
            ReadingCards.save(base,new JSONArray().put(ReadingCards.card("dialogue","حوار","dialogue",source,second,true)
                .put("fontSize",44)));
            server.subtitle("ثاني سطر",3000);
            assertEquals(2,counting.cardReads);
            JSONObject secondResult=Status.areaCaptions.get("dialogue");
            assertEquals(44,secondResult.getInt("fontSize"));
            assertEquals(.55,secondResult.getJSONObject("output").getDouble("top"),.001);
        }finally{server.stop();Status.areaCaptions.remove("dialogue");}
    }

    private static final class CountingContext extends ContextWrapper {
        int cardReads;
        CountingContext(Context base){super(base);}
        @Override public Context getApplicationContext(){return this;}
        @Override public SharedPreferences getSharedPreferences(String name,int mode){
            if("reading".equals(name))cardReads++;
            return super.getSharedPreferences(name,mode);
        }
    }
}
