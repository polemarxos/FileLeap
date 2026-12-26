package com.polemarxos.fileleap

import com.polemarxos.fileleap.core.*
import com.polemarxos.fileleap.support.*
import org.junit.After
import org.junit.Assert.*
import org.junit.Test
import java.io.File
import java.net.InetAddress
import java.security.KeyPairGenerator
import java.security.Signature
import java.security.spec.ECGenParameterSpec
import java.util.concurrent.atomic.AtomicReference

class CoreTests {
    private val dir = File(System.getProperty("java.io.tmpdir"), "fl-" + randomBytes(6).hex()).apply { mkdirs() }
    private val nodes = ArrayList<Node>()
    @After fun clean() { nodes.forEach { it.stop() }; dir.deleteRecursively() }

    private class Side(val node: Node, val settings: Settings, val folder: File, val added: MutableList<Transfer>, val codes: MutableList<String>)
    private fun side(name: String, udp: Int, yes: Boolean = true): Side {
        val st = object : Settings { override val name = name; override var askBefore = false; override var peers = listOf<Peer>() }
        val folder = File(dir, name)
        val codes = ArrayList<String>()
        val added = java.util.Collections.synchronizedList(ArrayList<Transfer>())
        val q = object : Questions {
            override fun sameCode(name: String, code: String, stop: Stop): Boolean { codes.add(code); return yes }
            override fun receive(name: String, title: String, files: Int, bytes: Long, stop: Stop) = yes
        }
        val n = Node(Identity.create(), st, q, object : Lan() { override val allowLoopback = true }, { FolderIncoming(folder) }, udpPort = udp)
        n.listener = object : Node.Listener { override fun transferAdded(t: Transfer) { added.add(t) } }
        n.start()
        nodes.add(n)
        return Side(n, st, folder, added, codes)
    }
    private fun wait(what: String, seconds: Int = 30, f: () -> Boolean) { repeat(seconds * 50) { if (f()) return; Thread.sleep(20) }; fail("Waited too long: $what") }
    private fun file(name: String, size: Int) = File(dir, "src/$name").apply { parentFile!!.mkdirs(); writeBytes(randomBytes(size)) }

    @Test fun pathsAndNames() {
        for (p in listOf("../../evil", "a/../b", "/etc/x", "a//b", ".", "")) assertNull(p, Names.safeParts(p))
        assertEquals("a_b_c", Names.safeName("a:b\\c"))
        assertEquals("photogpj.apk", Names.safeName("photo\u202Egpj.apk"))
        assertEquals("_.nomedia", Names.safeName(".nomedia"))
        assertEquals("_", Names.safeName("\r\n"))
        assertEquals("Φωτογραφία 🙂.jpg", Names.safeName("Φωτογραφία 🙂.jpg"))
        assertTrue(Names.safeName("α".repeat(400) + ".jpg").let { it.toByteArray().size <= 220 && it.endsWith(".jpg") })
        assertEquals("a (2).tar", Names.numbered("a.tar", 2))
        assertEquals("Maria", Names.deviceName("Maria\n\u202E"))
    }

    @Test fun onlyLocalAddresses() {
        val lan = Lan()
        for (a in listOf("192.168.1.5", "10.1.2.3", "172.16.0.9", "169.254.3.3")) assertTrue(a, lan.isLocal(InetAddress.getByName(a)))
        for (a in listOf("8.8.8.8", "172.32.0.1", "127.0.0.1", "2001:db8::1")) assertFalse(a, lan.isLocal(InetAddress.getByName(a)))
        for (a in listOf("evil.example", "1.2.3", "1.2.3.4.5", "256.1.1.1", "0x7f.1.1.1", "")) assertNull(a, lan.parse(a))
    }

    @Test fun keysOffTheCurveAreRefused() {
        val k = Identity.create().publicKey
        Curve.key(k)
        k[64] = (k[64].toInt() xor 1).toByte()
        assertThrows(ProtocolException::class.java) { Curve.key(k) }
    }

    @Test fun nearbyPairingNeedsBoth() {
        for ((a, b, ok) in listOf(Triple(true, true, true), Triple(true, false, false), Triple(false, true, false))) {
            val x = side("A", 48100, a)
            val y = side("B", 48101, b)
            y.node.visible = true
            val r = AtomicReference("")
            try { x.node.pairWith(Nearby(y.node.me.id.take(32), "B", "android", "127.0.0.1", y.node.port, 0)) } catch (e: ProtocolException) { r.set(e.code) }
            assertEquals(if (ok) "" else "refused", r.get())
            assertEquals(x.codes, y.codes)
            Thread.sleep(200)
            assertEquals(if (ok) 1 else 0, x.settings.peers.size)
            assertEquals(if (ok) 1 else 0, y.settings.peers.size)
            x.node.stop(); y.node.stop()
        }
    }

    @Test fun filesArriveAndCancelWorks() {
        val x = side("A", 48110)
        val y = side("B", 48111)
        x.settings.peers = listOf(Peer(y.node.me.id, "B", "android", "127.0.0.1", y.node.port))
        val f = file("big.bin", 20_000_000)
        val refused = x.node.send(x.settings.peers[0], "x") { itemsOf(f) }
        wait("refused") { refused.isOver }
        assertEquals("unpaired", refused.error)
        y.settings.peers = listOf(Peer(x.node.me.id, "A", "android", "127.0.0.1", x.node.port))
        val t = x.node.send(x.settings.peers[0], "x") { itemsOf(f) }
        wait("done") { t.isOver }
        assertEquals(State.Done, t.state)
        assertArrayEquals(f.readBytes(), File(y.folder, "big.bin").readBytes())
        for (bySender in listOf(true, false)) {
            y.added.clear()
            // content that never ends by itself
            val c = x.node.send(x.settings.peers[0], "x") { listOf(Item("long.bin", 1L shl 33, 0) { object : java.io.InputStream() { override fun read() = 0; override fun read(b: ByteArray, o: Int, n: Int) = n } }) }
            wait("running") { y.added.firstOrNull()?.let { it.done > 1_000_000 } == true }
            (if (bySender) c else y.added[0]).cancel()
            wait("both over", 8) { c.isOver && y.added[0].isOver }
            assertNotEquals(State.Done, c.state)
            assertNotEquals(State.Done, y.added[0].state)
            wait("part removed", 5) { !File(y.folder, "part").exists() }
        }
    }

    @Test fun onlySignedUpdates() {
        val k = KeyPairGenerator.getInstance("EC").apply { initialize(ECGenParameterSpec("secp256r1")) }.generateKeyPair()
        val sums = ("# FileLeap 1.2.0\n" + "a".repeat(64) + "  FileLeap.apk\n").toByteArray()
        val sig = Signature.getInstance("SHA256withECDSA").run { initSign(k.private); update(sums); sign() }
        val pub = k.public.encoded.b64()
        assertEquals("a".repeat(64), Updater.hashFor(sums, sig, pub, "1.2.0", "FileLeap.apk"))
        assertThrows(java.io.IOException::class.java) { Updater.hashFor(sums, sig, pub, "1.3.0", "FileLeap.apk") }
        assertThrows(java.io.IOException::class.java) { Updater.hashFor(sums, sig, Updater.KEY, "1.2.0", "FileLeap.apk") }
        assertThrows(java.io.IOException::class.java) { Updater.hashFor(sums + 32, sig, pub, "1.2.0", "FileLeap.apk") }
        assertEquals("1.2.0", Updater.versionFrom("https://github.com/polemarxos/FileLeap/releases/tag/1.2.0"))
        assertNull(Updater.versionFrom("https://evil.example/polemarxos/FileLeap/releases/tag/1.2.0"))
        assertTrue(Updater.isNewer("1.10.0", "1.9.9"))
        assertFalse(Updater.isNewer("1.0.0", "1.0.0"))
    }

    /** Against the Windows app's own code (interop/), when it has been built. */
    @Test fun withTheWindowsApp() {
        val dll = System.getProperty("interop")
        org.junit.Assume.assumeTrue(dll != null)
        val x = side("Phone", 48120)
        val p = ProcessBuilder("dotnet", dll, "PC", File(dir, "pc").path, "48121", "loopback").redirectErrorStream(true).start()
        val lines = java.util.Collections.synchronizedList(ArrayList<String>())
        Thread { p.inputStream.bufferedReader().forEachLine { lines.add(it) } }.apply { isDaemon = true }.start()
        fun say(s: String) { p.outputStream.write((s + "\n").toByteArray()); p.outputStream.flush() }
        fun line(start: String): String { wait(start) { synchronized(lines) { lines.any { it.startsWith(start) } } }; return synchronized(lines) { lines.last { it.startsWith(start) } } }
        try {
            line("READY"); say("visible on"); say("qr")
            val o = org.json.JSONObject(String(java.util.Base64.getUrlDecoder().decode(line("QR").removePrefix("QR FILELEAP1:"))))
            o.put("a", org.json.JSONArray(listOf("127.0.0.1")))
            x.node.pairWithQr("FILELEAP1:" + o.toString().toByteArray().b64())
            line("PAIRED")
            val f = file("photo 1.jpg", 5_000_000)
            val t = x.node.send(x.settings.peers[0], "x") { itemsOf(f) }
            wait("sent") { t.isOver }
            assertEquals("", t.error)
            assertArrayEquals(f.readBytes(), File(dir, "pc/in/photo 1.jpg").readBytes())
            say("send " + f.path)
            wait("received") { x.added.any { !it.outgoing && it.isOver } }
            assertArrayEquals(f.readBytes(), File(x.folder, "photo 1.jpg").readBytes())
        } finally { p.destroy() }
    }
}
