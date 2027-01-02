package io.github.pedropasinn.mobilepad

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class SetupFileTest {
    private val layout = "lt=5.2,-0.2,1.15,1.0,0\n[{\"id\":\"mk8_back\",\"label\":\"TRÁS\"}]"

    @Test fun `a setup comes back as it left`() {
        val all = mapOf("layout_land" to layout, "preset_edit_MARIO_KART_8_land" to layout, "skin" to "VIOLET", "layout_port" to "")
        assertEquals(all, SetupFile.decode(SetupFile.encode(all)))
    }

    @Test fun `what belongs to the phone stays out, both ways`() {
        val all = mapOf("skin" to "VIOLET", "device_id" to 7L, "known_hosts" to "x", "cable_name" to "pc", "rumble" to true)
        assertEquals(mapOf("skin" to "VIOLET"), SetupFile.decode(SetupFile.encode(all)))
        assertEquals(mapOf("skin" to "OLED"),
            SetupFile.decode("""{"mobilepad_setup":1,"values":{"skin":"OLED","known_hosts":"x","last_target":"y","theme":3}}"""))
    }

    @Test fun `another file is refused`() {
        listOf("", "nada", "[]", "{}", """{"values":{"skin":"VIOLET"}}""", """{"mobilepad_setup":1}""",
            """{"mobilepad_setup":1,"values":{"known_hosts":"x"}}""").forEach { assertNull(it, SetupFile.decode(it)) }
    }

    @Test fun `profiles are added to the ones here`() {
        fun profile(id: String, name: String) = GameProfile(id, name, "VIOLET", "", "", "", "AUTO", "", "", "")
        val here = GameProfile.listToJson(listOf(profile("a", "Kart"), profile("b", "Zelda")))
        val file = GameProfile.listToJson(listOf(profile("b", "Zelda novo"), profile("c", "Pokémon")))
        assertEquals(listOf("Kart", "Zelda novo", "Pokémon"),
            GameProfile.listFromJson(SetupFile.mergeProfiles(here, file)).map { it.name })
    }

    @Test fun `macros that do not parse are left out, the rest comes in`() {
        fun file(macros: String) = org.json.JSONObject().put("mobilepad_setup", 1)
            .put("values", org.json.JSONObject().put("skin", "VIOLET").put("macros_v2", macros)).toString()
        assertEquals(mapOf("skin" to "VIOLET"), SetupFile.decode(file("{ nada")))
        assertEquals(mapOf("skin" to "VIOLET"), SetupFile.decode(file("""{"macros":[{"name":"x"}]}""")))
        val example = io.github.pedropasinn.mobilepad.macro.MacroConfig.EXAMPLE
        assertEquals(mapOf("skin" to "VIOLET", "macros_v2" to example), SetupFile.decode(file(example)))
    }

    @Test fun `a layout with impossible numbers keeps only what can be drawn`() {
        val read = io.github.pedropasinn.mobilepad.ui.PadLayout.decode(
            "lt=NaN,0,1,1,0;rt=5,0,Infinity,1,0;face=5,2,1.2,1,0\n" +
                """[{"id":"a","fx":1e999},{"id":"b","fx":0.2}]""",
        )
        assertEquals(setOf("face"), read.tweaks.keys)
        assertEquals(listOf("b"), read.buttons.map { it.id })
    }
}
