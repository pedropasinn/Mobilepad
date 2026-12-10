package io.github.pedropasinn.mobilepad.net

import org.json.JSONArray
import org.json.JSONException

/**
 * A program the PC offers to start (a game library, a single game): the companion sends the list
 * from its `launchers.json` and starts one by [id]; the command itself never leaves the PC.
 * [layout] is the controller layout that suits it (a LayoutPreset name), empty when it says none.
 */
data class PcLauncher(val id: String, val name: String, val layout: String) {
    companion object {
        /** The list in a [io.github.pedropasinn.mobilepad.protocol.Wire.TYPE_LAUNCH_LIST] payload; empty when malformed. */
        fun parseList(payload: ByteArray): List<PcLauncher> = try {
            val array = JSONArray(String(payload, Charsets.UTF_8))
            (0 until array.length()).mapNotNull { i ->
                val o = array.optJSONObject(i) ?: return@mapNotNull null
                val id = o.optString("id")
                if (id.isEmpty()) null else PcLauncher(id, o.optString("name").ifEmpty { id }, o.optString("layout"))
            }
        } catch (_: JSONException) {
            emptyList()
        }
    }
}
