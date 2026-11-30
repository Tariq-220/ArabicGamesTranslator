// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;
import java.util.regex.Pattern;
final class MessageText {
 private static final Pattern TAIL=Pattern.compile("(?<=[.!?])\\s+(?=[^\\r\\n]{0,24}[•|_])(?:[•|_\\s]*[B-HJ-Zb-hj-z]['’]?\\s*){2,6}$");
 static String clean(String value){return TAIL.matcher(value).replaceAll("");}
}
