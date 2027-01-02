package io.github.pedropasinn.mobilepad

import io.github.pedropasinn.mobilepad.macro.MacroConfig
import org.json.JSONObject

/**
 * The controller's setup as a file: layouts, the edited presets, game profiles, macros, motion and
 * look, to take to another phone. Values travel in the text form the preferences use. What belongs
 * to this phone or its network (identity, computers, Bluetooth, imported skins) stays out, also when
 * a file brings it.
 */
object SetupFile {
    private const val MARK = "mobilepad_setup"
    private const val EDITED = "preset_edit_"
    private val KEYS = setOf(
        "layout_land", "layout_port", "layout_alt_land", "layout_alt_port", "preset_name", "alt_preset_name",
        "button_names", "remap", "macros_v2", "motion", "skin", "theme", "orientation", "profiles", "active_profile",
    )
    /** Far above any real setup. */
    const val MAX_CHARS = 2_000_000

    private fun travels(key: String) = key in KEYS || key.startsWith(EDITED)

    fun encode(all: Map<String, *>): String {
        val values = JSONObject()
        all.toSortedMap().forEach { (key, value) -> if (travels(key) && value is String) values.put(key, value) }
        return JSONObject().put(MARK, 1).put("values", values).toString(1)
    }

    /** Macros that do not parse would leave the phone without any: the ones here stay. */
    private fun usable(key: String, value: String) =
        key != "macros_v2" || runCatching { MacroConfig.parse(value) }.isSuccess

    /** The values to store, or null when the text is not a setup file. */
    fun decode(text: String): Map<String, String>? = runCatching {
        if (text.length > MAX_CHARS) return null
        val root = JSONObject(text)
        if (root.optInt(MARK) != 1) return null
        val values = root.getJSONObject("values")
        values.keys().asSequence().filter(::travels)
            .mapNotNull { key -> (values.get(key) as? String)?.takeIf { usable(key, it) }?.let { key to it } }.toMap()
            .takeIf { it.isNotEmpty() }
    }.getOrNull()

    /** Profiles of both phones; of the same one, the file's. */
    fun mergeProfiles(here: String?, file: String): String {
        val coming = GameProfile.listFromJson(file)
        val ids = coming.map { it.id }.toSet()
        return GameProfile.listToJson(GameProfile.listFromJson(here).filter { it.id !in ids } + coming)
    }
}
