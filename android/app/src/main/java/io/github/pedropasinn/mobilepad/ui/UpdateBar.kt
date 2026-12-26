package io.github.pedropasinn.mobilepad.ui

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.SystemUpdate
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import io.github.pedropasinn.mobilepad.R
import io.github.pedropasinn.mobilepad.str
import io.github.pedropasinn.mobilepad.update.UpdateState

/** What the pages show of a new version. */
class UpdatePanel(
    val state: UpdateState = UpdateState.None,
    /** The player closed the notice of this version: it stays only in "About". */
    val hidden: Boolean = false,
    val onInstall: () -> Unit = {},
    val onHide: () -> Unit = {},
    val onCheck: () -> Unit = {},
) {
    val words: String?
        get() = when (state) {
            UpdateState.None -> null
            is UpdateState.Available -> str(R.string.update_available, state.release.version)
            is UpdateState.Downloading -> str(R.string.update_downloading, state.percent)
            is UpdateState.Installing -> str(R.string.update_confirm)
            is UpdateState.Failed -> str(R.string.update_failed)
        }
    val action: String?
        get() = when (state) {
            is UpdateState.Available -> str(R.string.update_now)
            is UpdateState.Failed, is UpdateState.Installing -> str(R.string.update_retry)
            else -> null
        }
}

/** One line on the first page: there is a new version, and the way to install it. */
@Composable
internal fun UpdateBar(u: UpdatePanel, closable: Boolean = true) {
    val words = u.words ?: return
    Row(
        Modifier.fillMaxWidth().glass(RoundedCornerShape(18.dp)).heightIn(min = 48.dp).padding(start = 12.dp, end = 4.dp, top = 4.dp, bottom = 4.dp),
        verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp),
    ) {
        IconTile(Icons.Rounded.SystemUpdate, Hue.GREEN, 30.dp)
        Text(words, Modifier.weight(1f), color = Ink, fontSize = 14.sp, lineHeight = 17.sp, fontWeight = FontWeight.ExtraBold, fontFamily = Rounded, maxLines = 2, overflow = TextOverflow.Ellipsis)
        u.action?.let { Chip(Icons.Rounded.SystemUpdate, it, onClick = u.onInstall) }
        if (closable && (u.state is UpdateState.Available || u.state is UpdateState.Failed)) IconButton(onClick = u.onHide, modifier = Modifier.size(40.dp)) {
            Icon(Icons.Rounded.Close, str(R.string.close), tint = Muted, modifier = Modifier.size(20.dp))
        }
    }
}
