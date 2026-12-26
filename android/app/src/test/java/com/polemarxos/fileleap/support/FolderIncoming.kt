package com.polemarxos.fileleap.support

import com.polemarxos.fileleap.core.*
import java.io.File
import java.security.MessageDigest

/** Received files in a plain folder, for tests on a computer. */
class FolderIncoming(private val root: File) : Incoming {
    private var part: File? = null
    private var out: java.io.OutputStream? = null
    private var md = MessageDigest.getInstance("SHA-256")
    override var written = 0L; private set
    override var result = ""
    override val hasPart get() = out != null
    init { root.mkdirs() }
    override fun freeSpace() = root.usableSpace
    override fun begin(item: Item) { dropPart(); part = File(root, "part"); out = part!!.outputStream(); md.reset(); written = 0 }
    override fun write(data: ByteArray, offset: Int, count: Int) { out!!.write(data, offset, count); md.update(data, offset, count); written += count }
    override fun commit(item: Item, sha: String): Boolean {
        out!!.close(); out = null
        if (written != item.size || md.digest().hex() != sha) { dropPart(); return false }
        val f = File(root, Names.safeParts(item.path)!!.joinToString("/"))
        f.parentFile!!.mkdirs()
        part!!.renameTo(f); part = null
        result = f.path
        return true
    }
    override fun makeFolder(item: Item) { File(root, Names.safeParts(item.path)!!.joinToString("/")).mkdirs() }
    override fun dropPart() { out?.close(); out = null; part?.delete(); part = null; written = 0 }
    override fun close() = dropPart()
}

fun itemsOf(vararg files: File): List<Item> = files.flatMap { top ->
    top.walkTopDown().filter { it.isFile || it.list().isNullOrEmpty() }.map {
        val rel = it.relativeTo(top.parentFile!!).path
        if (it.isFile) Item(rel, it.length(), it.lastModified()) { it.inputStream() } else Item(rel, 0, 0, true)
    }
}
