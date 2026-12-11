package dev.arabicgames.phone;

import static org.junit.Assert.*;
import org.json.JSONObject;
import org.junit.Test;

public class PhoneCardDisplayTest {
    @Test public void allPhoneVariantsReplaceTheSameReceiverArea() throws Exception {
        for (String id : new String[]{"phone", "car-phone", "bike-phone", "imported-phone"}) {
            JSONObject card = new JSONObject().put("id", id).put("kind", "phone");
            assertEquals("phone", ReadingCards.displayId(card));
        }
        assertEquals("notification", ReadingCards.displayId(
                new JSONObject().put("id", "notification").put("kind", "notification")));
    }

    @Test public void missingPhoneUsesAShortDefaultWithoutOverwritingCustomTiming() throws Exception {
        JSONObject card = new JSONObject();
        assertEquals(180, ReadingCards.phoneGoneMs(card));
        assertEquals(650, ReadingCards.phoneGoneMs(card.put("phoneGoneMs", 650)));
    }
}
