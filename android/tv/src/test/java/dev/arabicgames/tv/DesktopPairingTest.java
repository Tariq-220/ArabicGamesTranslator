// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.tv;
import org.junit.Test;import static org.junit.Assert.*;import java.net.InetAddress;
public class DesktopPairingTest{
 @Test public void proofMatchesWindowsAndNonceCannotBeReplayed()throws Exception{String nonce="ab".repeat(16),salt="cd".repeat(16);assertEquals("92f17e93c7fb937cfe0d41ae9eabe8583dd7af577ea91b521776dd47fa541792",DesktopPairing.proof("12345678",nonce,salt,"8787"));assertNotEquals(DesktopPairing.proof("12345678",nonce,salt,"8787"),DesktopPairing.proof("12345678",nonce,salt,"8788"));assertNotEquals(DesktopPairing.proof("12345678",nonce,salt,"8787"),DesktopPairing.proof("12345678",nonce,"dc".repeat(16),"8787"));assertTrue(DesktopPairing.privateIp(InetAddress.getByName("192.168.3.8")));assertFalse(DesktopPairing.privateIp(InetAddress.getByName("8.8.8.8")));}
}
