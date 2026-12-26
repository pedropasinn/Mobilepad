package io.github.pedropasinn.mobilepad.update

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class ReleaseTest {
    @Test fun versionsCompareAsNumbers() {
        assertTrue(Release.isNewer("0.10.0", "0.9.1"))
        assertTrue(Release.isNewer("1.0", "0.9.9"))
        assertTrue(Release.isNewer("0.3.0.1", "0.3.0"))
        assertFalse(Release.isNewer("0.3.0", "0.3.0"))
        assertFalse(Release.isNewer("0.3", "0.3.0"))
        assertFalse(Release.isNewer("0.2.9", "0.3.0"))
        assertFalse(Release.isNewer("com-amiibo", "0.3.0"))
    }

    private fun answer(name: String, digest: String) =
        """{"tag_name":"v0.4.0","assets":[{"name":"Mobilepad-Switch.zip","browser_download_url":"z","size":1,"digest":"sha256:00"},
           {"name":"$name","browser_download_url":"https://x/a.apk","size":123,"digest":$digest}]}"""

    @Test fun picksTheApkAmongTheFiles() {
        val r = Release.parse(answer("Mobilepad-v0.4.0.apk", "\"sha256:AB12\""))
        assertEquals(Release("0.4.0", "https://x/a.apk", 123, "ab12"), r)
        assertEquals(r, Release.decode(r!!.encode()))
    }

    @Test fun nothingToOfferWithoutAnApkThatCanBeChecked() {
        assertNull(Release.parse(answer("Mobilepad.ipa", "\"sha256:ab\"")))
        assertNull(Release.parse(answer("Mobilepad.apk", "null")))
        assertNull(Release.parse("""{"message":"Not Found"}"""))
        assertNull(Release.parse("<html>"))
        assertNull(Release.decode(""))
    }
}
