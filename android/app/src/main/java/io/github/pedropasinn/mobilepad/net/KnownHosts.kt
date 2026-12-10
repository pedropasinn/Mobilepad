package io.github.pedropasinn.mobilepad.net

/**
 * Computers this phone has connected to over Wi-Fi, most recent first, so the next connection is
 * one tap. Stored as one line per host: "name\thost\tport".
 */
object KnownHosts {
    const val LIMIT = 4
    /** Name of a host that answered without one (QR or typed address, TCP-only discovery). */
    const val UNNAMED = "Mobilepad"

    fun decode(text: String): List<FoundHost> = text.lines().mapNotNull { line ->
        val parts = line.split('\t')
        val port = parts.getOrNull(2)?.toIntOrNull() ?: return@mapNotNull null
        if (parts[0].isBlank() || parts[1].isBlank()) null else FoundHost(parts[0], parts[1], port)
    }

    fun encode(hosts: List<FoundHost>): String =
        hosts.joinToString("\n") { "${it.name.replace('\t', ' ').replace('\n', ' ')}\t${it.host}\t${it.port}" }

    /**
     * [host] goes first. It replaces the entry at the same address and the one with the same name
     * (the computer got another address); an unnamed host keeps the name already known for its address.
     */
    fun remember(known: List<FoundHost>, host: FoundHost): List<FoundHost> {
        val sameAddress = known.firstOrNull { it.host == host.host && it.port == host.port }
        val named = if (host.name == UNNAMED && sameAddress != null) host.copy(name = sameAddress.name) else host
        val rest = known.filterNot {
            (it.host == named.host && it.port == named.port) || (named.name != UNNAMED && it.name == named.name)
        }
        return (listOf(named) + rest).take(LIMIT)
    }

    /** Where a remembered computer is now, among the hosts a search found: same name, else same address. */
    fun locate(known: FoundHost, found: List<FoundHost>): FoundHost? =
        found.firstOrNull { known.name != UNNAMED && it.name == known.name }
            ?: found.firstOrNull { it.host == known.host && it.port == known.port }

    /** Remembered computers first, then the ones a search found that are not among them. */
    fun merge(known: List<FoundHost>, found: List<FoundHost>): List<FoundHost> =
        known + found.filter { f -> known.none { (it.host == f.host && it.port == f.port) || (f.name != UNNAMED && it.name == f.name) } }
}
