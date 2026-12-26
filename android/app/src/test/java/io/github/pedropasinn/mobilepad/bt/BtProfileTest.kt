package io.github.pedropasinn.mobilepad.bt

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotSame
import org.junit.Test

class BtProfileTest {
    private val address = byteArrayOf(1, 2, 3, 4, 5, 6)

    @Test
    fun `saved ids and picker order stay compatible`() {
        assertEquals(listOf("generic", "xbox", "playstation", "switch"), BtProfile.entries.map { it.id })
        val hosts = BtProfile.entries.map { SavedHost("00:11:22:33:44:55", "Test PC", it.id) }
        val saved = SavedHosts.decode(SavedHosts.encode(hosts))
        assertEquals(BtProfile.entries.toList(), saved.map { BtProfile.fromId(it.profile) })
        assertEquals(BtProfile.DUALSENSE, BtProfile.fromId("playstation"))
        assertEquals(BtProfile.GENERIC, BtProfile.fromId("unknown"))
    }

    @Test
    fun `each selection builds a separate profile with the advertised transport`() {
        for (mode in BtProfile.entries) {
            val profile = mode.create(address)
            assertEquals(mode.id, profile.id)
            assertNotSame(profile, mode.create(address))
            assertEquals(mode.transport == BtProfile.Transport.LE, profile.ble != null)
        }
    }
}
