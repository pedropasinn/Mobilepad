package io.github.pedropasinn.mobilepad.bt

/** A device this phone was a controller for: [profile] is what it was ([HidProfile.id]). */
data class SavedHost(val address: String, val name: String, val profile: String)

/** Devices played on over Bluetooth, most recent first. Stored as one line each: "address\tprofile\tname". */
object SavedHosts {
    const val LIMIT = 8

    fun decode(text: String): List<SavedHost> = text.lines().mapNotNull { line ->
        val p = line.split('\t', limit = 3)
        if (p.size == 3 && p.all { it.isNotBlank() }) SavedHost(p[0], p[2], p[1]) else null
    }

    fun encode(hosts: List<SavedHost>): String =
        hosts.joinToString("\n") { "${it.address}\t${it.profile}\t${it.name.replace('\t', ' ').replace('\n', ' ')}" }

    /** [host] goes first. The same device as another controller is another entry; an unnamed one keeps the name known. */
    fun remember(saved: List<SavedHost>, host: SavedHost): List<SavedHost> {
        val known = saved.firstOrNull { it.address == host.address }?.name
        val named = if (host.name == host.address && known != null) host.copy(name = known) else host
        return (listOf(named) + saved.filterNot { it.address == host.address && it.profile == host.profile }).take(LIMIT)
    }

    fun forget(saved: List<SavedHost>, host: SavedHost) = saved.filterNot { it.address == host.address && it.profile == host.profile }
}
