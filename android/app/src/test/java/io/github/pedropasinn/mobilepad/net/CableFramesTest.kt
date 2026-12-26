package io.github.pedropasinn.mobilepad.net

import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class CableFramesTest {
    private fun read(bytes: ByteArray, count: Int = bytes.size): List<Triple<Int, Int, ByteArray>> {
        val out = ArrayList<Triple<Int, Int, ByteArray>>()
        CableFrames.read(bytes, count) { type, id, offset, length -> out += Triple(type, id, bytes.copyOfRange(offset, offset + length)) }
        return out
    }

    /** The same bytes as in pc-companion/Tests: both ends must agree. */
    @Test fun layout() = assertArrayEquals(byteArrayOf(2, 7, 3, 0, 1, 2, 3), CableFrames.frame(CableFrames.DATA, 7, byteArrayOf(1, 2, 3)))

    @Test fun framesOfOneTransferComeBackWhole() {
        val big = ByteArray(CableFrames.MAX_DATA) { it.toByte() }
        val all = read(CableFrames.frame(CableFrames.OPEN, 200) + CableFrames.frame(CableFrames.DATA, 200, big))
        assertEquals(listOf(CableFrames.OPEN, CableFrames.DATA), all.map { it.first })
        assertEquals(200, all[1].second)
        assertArrayEquals(big, all[1].third)
        assertTrue(CableFrames.frame(CableFrames.DATA, 0, big).size < 512)
    }

    @Test fun cutFramesAreIgnored() {
        val whole = CableFrames.frame(CableFrames.DATA, 1, ByteArray(4))
        assertTrue(read(whole, whole.size - 1).isEmpty())
        assertTrue(read(byteArrayOf(2, 1, -1, -1, 0)).isEmpty())
    }
}
