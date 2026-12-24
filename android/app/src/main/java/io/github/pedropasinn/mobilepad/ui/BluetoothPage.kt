package io.github.pedropasinn.mobilepad.ui

import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Bluetooth
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.Computer
import androidx.compose.material3.Button
import androidx.compose.material3.Icon
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import io.github.pedropasinn.mobilepad.R
import io.github.pedropasinn.mobilepad.bt.DualSenseProfile
import io.github.pedropasinn.mobilepad.bt.GenericGamepadProfile
import io.github.pedropasinn.mobilepad.bt.SavedHost
import io.github.pedropasinn.mobilepad.bt.SwitchProProfile
import io.github.pedropasinn.mobilepad.bt.XboxProfile
import io.github.pedropasinn.mobilepad.str

/** State and actions of the Bluetooth page. [pairedHosts]: address to name, the ones not among [saved]. */
class BluetoothPanel(
    val active: Boolean,
    val status: String,
    val pairedHosts: List<Pair<String, String>>,
    val onStart: () -> Unit,
    val onVisible: () -> Unit,
    val onDisable: () -> Unit,
    val profileId: String,
    val onProfile: (String) -> Unit,
    val onConnect: (String) -> Unit,
    /** Name shown to hosts in the generic mode ("" = the phone's own, [phoneName]). */
    val btName: String = "",
    val phoneName: String = "",
    val onBtName: (String) -> Unit = {},
    /** The phone's own Bluetooth, turned on and off from here. */
    val phoneOn: Boolean = false,
    val onPhone: (Boolean) -> Unit = {},
    val saved: List<SavedHost> = emptyList(),
    val onSaved: (SavedHost) -> Unit = {},
    val onForget: (SavedHost) -> Unit = {},
    /** This phone can say it is a gamepad, which a Switch with a recent system asks for. */
    val switchAccepts: Boolean = true,
)

/** What the phone can be over Bluetooth. */
internal enum class BtMode(val id: String, val label: Int, val note: Int, val icon: ImageVector, val hue: Hue) {
    GENERIC(GenericGamepadProfile.ID, R.string.bt_mode_generic, R.string.bt_note_generic, Icons.Rounded.Computer, Hue.VIOLET),
    XBOX(XboxProfile.ID, R.string.bt_mode_xbox, R.string.bt_note_xbox, XboxGuide, Hue.GREEN),
    PLAYSTATION(DualSenseProfile.ID, R.string.bt_mode_playstation, R.string.bt_note_playstation, PsTriangle, Hue.BLUE),
    SWITCH(SwitchProProfile.ID, R.string.bt_mode_switch, R.string.bt_note_switch, SwitchConsoleIcon, Hue.ROSE);

    companion object {
        fun of(id: String) = entries.firstOrNull { it.id == id } ?: GENERIC
    }
}

/** Devices used before on one side, one tap from playing; what to be for a new one on the other. */
@Composable
internal fun BluetoothPage(wide: Boolean, bt: BluetoothPanel) {
    if (wide) Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(14.dp)) {
        Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(10.dp)) { Devices(bt); BluetoothName(bt) }
        Column(Modifier.weight(1.15f), verticalArrangement = Arrangement.spacedBy(10.dp)) { NewDevice(bt) }
    } else {
        Devices(bt)
        NewDevice(bt)
        BluetoothName(bt)
    }
}

@Composable
private fun Devices(bt: BluetoothPanel) {
    val p = LocalPalette.current
    Row(
        Modifier.fillMaxWidth().glass(BlockShape).padding(horizontal = 16.dp, vertical = 10.dp),
        verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp),
    ) {
        IconTile(Icons.Rounded.Bluetooth, if (bt.phoneOn) Hue.BLUE else Hue.SLATE, 36.dp)
        Text(str(R.string.bt_phone), color = p.text, fontSize = 15.sp, fontWeight = FontWeight.ExtraBold, fontFamily = Rounded, modifier = Modifier.weight(1f), maxLines = 2)
        AppSwitch(bt.phoneOn, bt.onPhone)
    }
    if (bt.saved.isNotEmpty()) SectionLabel(str(R.string.bt_saved), Modifier.padding(start = 6.dp))
    bt.saved.forEach { host ->
        val mode = BtMode.of(host.profile)
        Device(mode.icon, mode.hue, host.name, str(mode.label), onForget = { bt.onForget(host) }) { bt.onSaved(host) }
    }
    if (bt.pairedHosts.isNotEmpty()) SectionLabel(str(R.string.bt_paired), Modifier.padding(start = 6.dp))
    bt.pairedHosts.forEach { (address, name) ->
        Device(Icons.Rounded.Computer, Hue.SLATE, name, "") { bt.onConnect(address) }
    }
}

@Composable
private fun Device(icon: ImageVector, hue: Hue, name: String, caption: String, onForget: (() -> Unit)? = null, onClick: () -> Unit) {
    val p = LocalPalette.current
    Row(
        Modifier.fillMaxWidth().glass(BlockShape).clickable(onClick = onClick).padding(start = 12.dp, top = 8.dp, bottom = 8.dp, end = 6.dp),
        verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp),
    ) {
        IconTile(icon, hue, 40.dp)
        Column(Modifier.weight(1f)) {
            Text(name, color = p.text, fontSize = 15.sp, fontWeight = FontWeight.ExtraBold, fontFamily = Rounded, maxLines = 1, overflow = TextOverflow.Ellipsis)
            if (caption.isNotEmpty()) Text(caption, color = p.muted, fontSize = 12.sp, fontWeight = FontWeight.Bold, fontFamily = Rounded, maxLines = 1)
        }
        if (onForget != null) Icon(
            Icons.Rounded.Close, str(R.string.bt_forget), tint = p.muted,
            modifier = Modifier.clickable(onClick = onForget).padding(12.dp).size(20.dp),
        ) else Row(Modifier.padding(end = 10.dp)) { Chevron() }
    }
}

@Composable
private fun NewDevice(bt: BluetoothPanel) {
    val p = LocalPalette.current
    val mode = BtMode.of(bt.profileId)
    Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        BtMode.entries.forEach { m ->
            Column(
                Modifier.weight(1f).glass(BlockShape, selected = m == mode).clickable { bt.onProfile(m.id) }.padding(horizontal = 4.dp, vertical = 12.dp),
                horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(8.dp),
            ) {
                IconTile(m.icon, m.hue, 44.dp)
                Text(str(m.label), color = p.text, fontSize = 12.sp, letterSpacing = (-0.2).sp, fontWeight = FontWeight.ExtraBold, fontFamily = Rounded, maxLines = 1, softWrap = false)
            }
        }
    }
    Column(Modifier.fillMaxWidth().glass(BlockShape).padding(16.dp), verticalArrangement = Arrangement.spacedBy(12.dp)) {
        val blocked = mode == BtMode.SWITCH && !bt.switchAccepts
        // What is happening now comes first, except when it cannot work: then that does.
        val first = if (blocked) str(R.string.bt_switch_blocked) else bt.status.ifEmpty { str(mode.note) }
        val second = when {
            bt.status.isEmpty() || mode == BtMode.GENERIC -> ""
            blocked -> bt.status
            else -> str(mode.note)
        }
        Text(first, color = p.text, fontSize = 14.sp, lineHeight = 19.sp, fontWeight = FontWeight.Bold, fontFamily = Rounded)
        val classic = mode == BtMode.GENERIC || mode == BtMode.SWITCH
        if (!bt.active) Button(onClick = bt.onStart, modifier = Modifier.fillMaxWidth().height(46.dp)) { Text(str(R.string.bt_pair_new)) }
        else if (classic) Button(onClick = bt.onVisible, modifier = Modifier.fillMaxWidth().height(46.dp)) { Text(str(R.string.bt_visible)) }
        if (second.isNotEmpty()) Note(second)
    }
}

/** The name hosts see when pairing in the generic mode; the other controllers have a name of their own. */
@Composable
private fun BluetoothName(bt: BluetoothPanel) {
    if (bt.profileId != GenericGamepadProfile.ID) return
    var name by remember(bt.btName) { mutableStateOf(bt.btName) }
    Row(horizontalArrangement = Arrangement.spacedBy(10.dp), verticalAlignment = Alignment.CenterVertically) {
        OutlinedTextField(
            name, { name = it }, singleLine = true, modifier = Modifier.weight(1f), label = { Text(str(R.string.bt_name)) },
            placeholder = { Text(bt.phoneName.ifBlank { str(R.string.bt_name_hint) }) },
        )
        if (name.trim() != bt.btName) Button(onClick = { bt.onBtName(name) }) { Text(str(R.string.profiles_save)) }
    }
}
