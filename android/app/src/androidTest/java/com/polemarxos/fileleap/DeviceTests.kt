package com.polemarxos.fileleap

import android.net.Uri
import android.provider.MediaStore
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import androidx.test.uiautomator.UiDevice
import com.polemarxos.fileleap.core.*
import org.junit.Assert.*
import org.junit.Assume.assumeTrue
import org.junit.Test
import org.junit.runner.RunWith
import java.io.File

/** On a real Android system: the Keystore, Downloads, the service, and a PC (interop/) on the other side of the network. */
@RunWith(AndroidJUnit4::class)
class DeviceTests {
    private val ins = InstrumentationRegistry.getInstrumentation()
    private val c = ins.targetContext
    private fun wait(what: String, seconds: Int = 40, f: () -> Boolean) { repeat(seconds * 10) { if (f()) return; Thread.sleep(100) }; fail("Waited too long: $what\n" + Log.text()) }
    private fun read(u: String) = c.contentResolver.openInputStream(Uri.parse(u))!!.use { it.readBytes() }

    @Test fun deviceKeyStaysInTheKeystore() {
        val a = DeviceKey.load()
        val b = DeviceKey.load()
        assertEquals(a.id, b.id)
        assertTrue(Identity.verify(a.publicKey, byteArrayOf(1, 2), a.sign(byteArrayOf(1, 2))))
        val ks = java.security.KeyStore.getInstance("AndroidKeyStore").apply { load(null) }
        assertNull("the private key can't be read", ks.getKey("fileleap-device", null).encoded)
    }

    @Test fun downloads() {
        val s = DownloadsIncoming(c)
        val data = randomBytes(300_000)
        val name = "δοκιμή-${randomBytes(3).hex()}"
        fun put(path: String, sha: String = sha256(data).hex()): Boolean { val i = Item(path, data.size.toLong(), 1_600_000_000_000); s.begin(i); s.write(data, 0, 100_000); s.write(data, 100_000, 200_000); return s.commit(i, sha) }
        assertTrue(put("$name.jpg"))
        assertArrayEquals(data, read(s.result))
        assertFalse("damaged content is refused", put("$name-bad.jpg", "0".repeat(64)))
        assertTrue(put("$name/sub/a.txt"))
        assertTrue(put("$name/b.unknownkind"))
        // a second transfer with the same folder gets a folder of its own
        val s2 = DownloadsIncoming(c)
        val i = Item("$name/c.txt", 3, 0)
        s2.begin(i); s2.write(byteArrayOf(1, 2, 3), 0, 3); assertTrue(s2.commit(i, sha256(byteArrayOf(1, 2, 3)).hex()))
        val found = ArrayList<String>()
        c.contentResolver.query(MediaStore.Downloads.EXTERNAL_CONTENT_URI, arrayOf(MediaStore.Downloads.RELATIVE_PATH, MediaStore.Downloads.DISPLAY_NAME), null, null, null)!!.use { while (it.moveToNext()) found.add(it.getString(0) + it.getString(1)) }
        for (p in listOf("$name.jpg", "$name/sub/a.txt", "$name/b.unknownkind", "$name (2)/c.txt")) assertTrue("$p in $found", "Download/FileLeap/$p" in found)
        assertTrue(found.none { "$name-bad" in it })
        assertTrue(s.freeSpace() > 0)
    }

    @Test fun otherAppsCantShareFilesFromInside() {
        assertFalse(Storage.allowed(c, Uri.fromFile(File(c.filesDir, "log.txt"))))
        assertFalse(Storage.allowed(c, Uri.parse("content://${c.packageName}.files/update/FileLeap.apk")))
        assertFalse(Storage.allowed(c, Uri.parse("content://0@${c.packageName}.files/update/FileLeap.apk")))
        assertTrue(Storage.allowed(c, Uri.parse("content://media/external/images/media/1")))
    }

    @Test fun withThePc() {
        val qr = InstrumentationRegistry.getArguments().getString("qr")
        assumeTrue(qr != null)
        Hub.prefs.welcomed = true
        c.startActivity(c.packageManager.getLaunchIntentForPackage(c.packageName)!!.addFlags(android.content.Intent.FLAG_ACTIVITY_NEW_TASK))
        wait("the app is open") { App.visible }
        Thread.sleep(1500)
        Hub.node.pairWithQr(qr!!)
        wait("the service runs") { UiDevice.getInstance(ins).executeShellCommand("dumpsys activity services ${c.packageName}").contains("isForeground=true") }
        val data = ByteArray(30_000_000) { (it * 31 + it / 1000).toByte() }
        val t = Hub.send(Hub.prefs.peers[0], "x") { listOf(Item("from phone.bin", data.size.toLong(), 0) { data.inputStream() }) }
        wait("sent") { t.isOver }
        assertEquals("", t.error)
        // the PC now sends the same file back, by asking this phone to connect to it; first with the app open, then closed
        wait("received") { Hub.rows.value.any { !it.outgoing && it.state == com.polemarxos.fileleap.core.State.Done } }
        assertArrayEquals(data, read(Hub.rows.value.first { !it.outgoing }.result))
        UiDevice.getInstance(ins).pressHome()
        wait("closed") { !App.visible }
        assertTrue("the service stays", UiDevice.getInstance(ins).executeShellCommand("dumpsys activity services ${c.packageName}").contains("isForeground=true"))
    }
}
