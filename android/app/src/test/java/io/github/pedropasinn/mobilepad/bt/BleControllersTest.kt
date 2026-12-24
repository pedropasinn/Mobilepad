package io.github.pedropasinn.mobilepad.bt

import io.github.pedropasinn.mobilepad.net.PlayTarget
import io.github.pedropasinn.mobilepad.protocol.Buttons
import io.github.pedropasinn.mobilepad.protocol.ControllerState
import io.github.pedropasinn.mobilepad.protocol.Feedback
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.util.concurrent.CopyOnWriteArrayList
import java.util.zip.CRC32

class BleControllersTest {
    private fun ByteArray.u8(i: Int) = this[i].toInt() and 0xFF
    private fun ByteArray.u16(i: Int) = u8(i) or (u8(i + 1) shl 8)

    private fun signedRight(seed: Int, id: Int, value: ByteArray): Boolean {
        val crc = CRC32().apply { update(seed); update(id); update(value, 0, value.size - 4) }.value.toInt()
        return ByteBuffer.wrap(value).order(ByteOrder.LITTLE_ENDIAN).getInt(value.size - 4) == crc
    }

    @Test fun `xbox report has sticks from the centre, 10-bit triggers and a hat that starts at one`() {
        val rest = XboxProfile.report(ControllerState.NEUTRAL)
        assertEquals(16, rest.size)
        assertEquals(32768, rest.u16(0)); assertEquals(32767, rest.u16(2)); assertEquals(0, rest.u8(12))
        val r = XboxProfile.report(ControllerState(Buttons.A or Buttons.GUIDE or Buttons.DPAD_UP or Buttons.DPAD_LEFT, leftX = 32767, leftY = 32767, rightY = -32768, rightTrigger = 255))
        assertEquals(65535, r.u16(0)); assertEquals(0, r.u16(2)); assertEquals(65535, r.u16(6))
        assertEquals(1023, r.u16(10)); assertEquals(8, r.u8(12)); assertEquals(0x1001, r.u16(13))
    }

    @Test fun `xbox rumble reaches the phone and ends`() {
        val got = mutableListOf<Feedback>()
        val p = XboxProfile().apply { onFeedback = { got += it } }
        p.onOutputReport(3, byteArrayOf(0x03, 0, 0, 100, 50, -1, 0, -1))
        p.onOutputReport(3, byteArrayOf(0x03, 0, 0, 0, 0, -1, 0, -1))
        assertEquals(listOf(Feedback(255, 127, 255), Feedback(0, 0, 255)), got)
    }

    private val sent = CopyOnWriteArrayList<Pair<Int, ByteArray>>()
    private val address = byteArrayOf(1, 2, 3, 4, 5, 6)

    @Test fun `dualsense starts with the short report and moves to the signed one when its calibration is read`() {
        val p = DualSenseProfile(address)
        p.attach { id, data -> sent += id to data; true }
        assertEquals(1, sent.single().first); assertEquals(9, sent.single().second.size)
        for ((id, size) in mapOf(0x05 to 40, 0x09 to 19, 0x20 to 63)) {
            val v = p.onGetReport(id)
            assertEquals(size, v.size)
            assertTrue("report $id", signedRight(0xA3, id, v))
        }
        assertArrayEquals(address.reversedArray(), p.onGetReport(0x09).copyOfRange(0, 6))
        p.onState(ControllerState(Buttons.A or Buttons.BACK, leftTrigger = 255))
        val until = System.nanoTime() + 1_000_000_000L
        while (sent.size < 2 && System.nanoTime() < until) Thread.sleep(2)
        val (id, v) = sent[1]
        assertEquals(0x31, id); assertEquals(77, v.size); assertTrue(signedRight(0xA1, id, v))
        assertEquals(255, v.u8(1 + 4)); assertEquals(0x28, v.u8(1 + 7)); assertEquals(0x14, v.u8(1 + 8))
        assertEquals(8192, v.u16(1 + 23)) // at rest, face up: 1 g out of the face
    }

    @Test fun `dualsense tells rumble and player`() {
        val got = mutableListOf<Feedback>()
        val p = DualSenseProfile(address).apply { onFeedback = { got += it } }
        val out = ByteArray(77); out[2] = 0x03; out[3] = 0x10; out[4] = 40; out[5] = 90; out[45] = 0x0A
        p.onOutputReport(0x31, out)
        assertEquals(Feedback(90, 40, 2), got.single())
    }

    @Test fun `identity says who made it`() =
        assertArrayEquals(byteArrayOf(2, 0x5E, 0x04, 0x13, 0x0B, 0x09, 0x05), BleHidServer.pnp(XboxProfile().ble))

    @Test fun `saved devices survive, newest first, one entry per controller`() {
        val tv = SavedHost("AA", "TV", "xbox"); val pc = SavedHost("BB", "PC\tnovo", "generic")
        val l = SavedHosts.remember(SavedHosts.remember(SavedHosts.remember(emptyList(), tv), pc), tv.copy(name = "AA"))
        assertEquals(listOf(tv, pc), l)
        assertEquals(listOf(tv, pc.copy(name = "PC novo")), SavedHosts.decode(SavedHosts.encode(l)))
        assertEquals(listOf(pc), SavedHosts.forget(l, tv))
        assertEquals(3, SavedHosts.remember(l, tv.copy(profile = "playstation")).size)
        assertEquals("TV", PlayTarget.rank(false, "", emptyList(), emptyList(), tv).single().name)
    }
}
