package io.github.pedropasinn.mobilepad.net

import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.ServerSocket

/** A way to start playing that the home screen offers: the cable, or a computer on the network. */
sealed interface PlayTarget {
    /** The computer's name; "" when it is not known (a cable never used before). */
    val name: String
    /** It answered (or the cable is set up) a moment ago: connecting should work. */
    val ready: Boolean
    /** Where to open the connection; null when it is not one of ours (Bluetooth). */
    fun target(): ConnectTarget?

    data class Cable(override val name: String) : PlayTarget {
        override val ready get() = true
        override fun target() = ConnectTarget.usb()
    }

    data class Network(val host: FoundHost, override val ready: Boolean) : PlayTarget {
        override val name get() = host.name
        override fun target() = host.target()
    }

    /** A device this phone was a Bluetooth controller for: no companion there. */
    data class Bluetooth(val host: io.github.pedropasinn.mobilepad.bt.SavedHost) : PlayTarget {
        override val name get() = host.name
        override val ready get() = true
        override fun target() = null
    }

    companion object {
        /**
         * What to offer, best first: the cable when the PC has set it up (lowest latency), then the
         * computers that answer on the network, those used before first, then the ones used before
         * that are silent now; between them, the last Bluetooth device. A computer that changed address is followed by its name.
         */
        fun rank(cable: Boolean, cableName: String, known: List<FoundHost>, seen: List<FoundHost>, bluetooth: io.github.pedropasinn.mobilepad.bt.SavedHost? = null): List<PlayTarget> {
            val used = known.map { k -> KnownHosts.locate(k, seen)?.let { Network(if (it.name == KnownHosts.UNNAMED) it.copy(name = k.name) else it, true) } ?: Network(k, false) }
            val new = KnownHosts.merge(used.map { it.host }, seen).drop(used.size).map { Network(it, true) }
            return (if (cable) listOf(Cable(cableName)) else emptyList()) +
                used.filter { it.ready } + new + listOfNotNull(bluetooth?.let(::Bluetooth)) + used.filterNot { it.ready }
        }

        /**
         * What to try, in order, when the player just taps Play: everything that seems to work; with
         * nothing answering, the last computer used (it may only be refusing the search).
         */
        fun attempts(ranked: List<PlayTarget>): List<PlayTarget> = ranked.filter { it.ready }.ifEmpty { ranked.take(1) }
    }
}

object CableLink {
    /** Whether a PC can be reached by cable: directly ([AccessoryLink]) or through "adb reverse". */
    fun ready(): Boolean = AccessoryLink.port != null || overAdb()

    /**
     * Whether a PC has set up this phone ("adb reverse" of the companion's port): the
     * phone's adb daemon then listens on that port, so it cannot be bound. Nothing is sent, so the
     * companion sees no connection.
     */
    fun overAdb(port: Int = ConnectTarget.COMPANION_PORT): Boolean = try {
        ServerSocket().use {
            it.reuseAddress = true
            it.bind(InetSocketAddress(InetAddress.getByAddress(byteArrayOf(127, 0, 0, 1)), port))
        }
        false
    } catch (_: java.io.IOException) {
        true
    }
}
