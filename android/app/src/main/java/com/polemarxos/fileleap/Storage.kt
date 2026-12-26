package com.polemarxos.fileleap

import android.content.ContentResolver
import android.content.ContentValues
import android.content.Context
import android.net.Uri
import android.os.Environment
import android.os.StatFs
import android.os.storage.StorageManager
import android.provider.DocumentsContract
import android.provider.DocumentsContract.Document
import android.provider.MediaStore
import android.provider.OpenableColumns
import android.webkit.MimeTypeMap
import com.polemarxos.fileleap.core.*
import java.io.File
import java.io.FileOutputStream
import java.io.IOException
import java.security.MessageDigest

fun mimeOf(name: String): String = MimeTypeMap.getSingleton().getMimeTypeFromExtension(name.substringAfterLast('.', "").lowercase()) ?: "application/octet-stream"

/** Common part of both kinds of folder: writes one file at a time and checks it. */
abstract class PhoneIncoming(protected val c: Context) : Incoming {
    protected val cr: ContentResolver = c.contentResolver
    protected var part: Uri? = null
    private var out: FileOutputStream? = null
    private var close: (() -> Unit)? = null
    private val md = MessageDigest.getInstance("SHA-256")
    /** Name the user's folder got here, for each folder that was sent. */
    protected val tops = HashMap<String, String>()
    private var results = 0
    final override var written = 0L; private set
    final override var result = ""; private set
    final override val hasPart get() = out != null

    protected abstract fun create(parts: List<String>): Uri
    /** Gives the finished file its name and returns its final address. */
    protected abstract fun publish(u: Uri, parts: List<String>, item: Item): Uri
    protected abstract fun delete(u: Uri)

    final override fun begin(item: Item) {
        dropPart()
        val u = create(Names.safeParts(item.path)!!)
        part = u
        val fd = cr.openFileDescriptor(u, "w") ?: throw IOException("No file")
        out = FileOutputStream(fd.fileDescriptor)
        close = { fd.close() }
        md.reset()
        written = 0
    }
    final override fun write(data: ByteArray, offset: Int, count: Int) { out!!.write(data, offset, count); md.update(data, offset, count); written += count }
    final override fun commit(item: Item, sha: String): Boolean {
        if (item.size > 50_000_000) try { out!!.fd.sync() } catch (_: IOException) {}
        closeFile()
        if (written != item.size || md.digest().hex() != sha) { dropPart(); return false }
        val u = publish(part!!, Names.safeParts(item.path)!!, item)
        part = null
        written = 0
        results++
        result = if (results == 1) u.toString() else ""
        return true
    }
    private fun closeFile() { try { out?.close(); close?.invoke() } finally { out = null; close = null } }
    final override fun dropPart() {
        try { closeFile() } catch (_: IOException) {}
        part?.let { try { delete(it) } catch (e: Exception) { Log.write("A part could not be deleted: $e") } }
        part = null
        written = 0
    }
    override fun close() = dropPart()

    protected fun space(dir: File) = try { StatFs(dir.path).availableBytes } catch (_: IllegalArgumentException) { Long.MAX_VALUE }
}

/** Downloads/FileLeap: needs no permission. */
class DownloadsIncoming(c: Context) : PhoneIncoming(c) {
    private val base = Environment.DIRECTORY_DOWNLOADS + "/FileLeap"
    @Suppress("DEPRECATION") private val root = File(Environment.getExternalStorageDirectory(), base)
    override fun freeSpace() = space(Environment.getDataDirectory())

    /** A folder is always a new one: nothing that was already there is mixed in. */
    private fun folder(parts: List<String>): String {
        if (parts.isEmpty()) return base
        val top = tops.getOrPut(parts[0]) { generateSequence(1) { it + 1 }.map { Names.numbered(parts[0], it) }.first { !File(root, it).exists() && !known("$base/$it/") } }
        return (listOf(base, top) + parts.drop(1)).joinToString("/")
    }
    private fun known(path: String) = cr.query(MediaStore.Downloads.EXTERNAL_CONTENT_URI, arrayOf(MediaStore.Downloads._ID), "${MediaStore.Downloads.RELATIVE_PATH} = ?", arrayOf(path), null)?.use { it.count > 0 } ?: false

    override fun create(parts: List<String>): Uri = cr.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, ContentValues().apply {
        put(MediaStore.Downloads.DISPLAY_NAME, parts.last())
        put(MediaStore.Downloads.MIME_TYPE, mimeOf(parts.last()))
        put(MediaStore.Downloads.RELATIVE_PATH, folder(parts.dropLast(1)))
        put(MediaStore.Downloads.IS_PENDING, 1)
    }) ?: throw IOException("Downloads can't be used")

    override fun publish(u: Uri, parts: List<String>, item: Item): Uri {
        cr.update(u, ContentValues().apply { put(MediaStore.Downloads.IS_PENDING, 0) }, null, null)
        if (item.time > 0) try {
            // the file's own date, where the phone allows it
            @Suppress("DEPRECATION") cr.query(u, arrayOf(MediaStore.Downloads.DATA), null, null, null)?.use { if (it.moveToFirst()) it.getString(0)?.let { p -> File(p).setLastModified(item.time) } }
        } catch (_: Exception) {}
        return u
    }
    override fun delete(u: Uri) { cr.delete(u, null, null) }
    override fun makeFolder(item: Item) { File(Environment.getExternalStorageDirectory(), folder(Names.safeParts(item.path)!!)).mkdirs() }
}

/** A folder the user chose, also on an SD card. */
class TreeIncoming(c: Context, private val tree: Uri, private val prefs: Prefs) : PhoneIncoming(c) {
    private class Dir(val uri: Uri, val names: HashSet<String>)
    private val dirs = HashMap<String, Dir>()
    private val root: Dir

    init {
        val u = DocumentsContract.buildDocumentUriUsingTree(tree, DocumentsContract.getTreeDocumentId(tree))
        root = try { Dir(u, names(u)) } catch (e: Exception) { throw IOException("The chosen folder is gone", e) }
        if (cr.persistedUriPermissions.none { it.uri == tree && it.isWritePermission }) throw IOException("No permission for the chosen folder")
    }

    private fun names(dir: Uri): HashSet<String> {
        val set = HashSet<String>()
        val cur = cr.query(DocumentsContract.buildChildDocumentsUriUsingTree(tree, DocumentsContract.getDocumentId(dir)), arrayOf(Document.COLUMN_DISPLAY_NAME), null, null, null) ?: throw IOException("The folder can't be read")
        cur.use { while (it.moveToNext()) it.getString(0)?.let { n -> set.add(n.lowercase()) } }
        return set
    }
    private fun free(d: Dir, name: String): String = generateSequence(1) { it + 1 }.map { Names.numbered(name, it) }.first { it.lowercase() !in d.names }

    private fun folder(parts: List<String>): Dir {
        var d = root
        var key = ""
        for ((i, p) in parts.withIndex()) {
            key += "/$p"
            val parent = d
            d = dirs.getOrPut(key) {
                val name = if (i == 0) free(parent, p) else p
                val u = DocumentsContract.createDocument(cr, parent.uri, Document.MIME_TYPE_DIR, name) ?: throw IOException("No folder")
                parent.names.add(name.lowercase())
                Dir(u, HashSet())
            }
        }
        return d
    }

    override fun freeSpace(): Long {
        val volume = DocumentsContract.getTreeDocumentId(tree).substringBefore(':')
        if (volume == "primary" || volume == "home") return space(Environment.getDataDirectory())
        val v = c.getSystemService(StorageManager::class.java).storageVolumes.find { it.uuid.equals(volume, true) }
        val dir = if (android.os.Build.VERSION.SDK_INT >= 30) v?.directory else File("/storage/$volume")
        return if (dir != null && dir.exists()) space(dir) else Long.MAX_VALUE
    }
    override fun create(parts: List<String>): Uri {
        val d = folder(parts.dropLast(1))
        val u = DocumentsContract.createDocument(cr, d.uri, "application/octet-stream", "fileleap-" + randomBytes(6).hex() + ".part") ?: throw IOException("No file")
        prefs.leftover = u.toString()
        return u
    }
    override fun publish(u: Uri, parts: List<String>, item: Item): Uri {
        val d = folder(parts.dropLast(1))
        val name = free(d, parts.last())
        val r = DocumentsContract.renameDocument(cr, u, name) ?: u
        d.names.add(name.lowercase())
        prefs.leftover = ""
        return r
    }
    override fun delete(u: Uri) { DocumentsContract.deleteDocument(cr, u); prefs.leftover = "" }
    override fun makeFolder(item: Item) { folder(Names.safeParts(item.path)!!) }
}

object Storage {
    fun incoming(c: Context, p: Prefs): Incoming = if (p.folder == "") DownloadsIncoming(c) else TreeIncoming(c, Uri.parse(p.folder), p)

    /** What a crash left behind. */
    fun sweep(c: Context, p: Prefs) {
        val l = p.leftover
        if (l != "") try { DocumentsContract.deleteDocument(c.contentResolver, Uri.parse(l)) } catch (_: Exception) {}
        p.leftover = ""
    }

    /** The folder in words. */
    fun label(p: Prefs): String {
        if (p.folder == "") return L("Downloads", "Λήψεις") + " / FileLeap"
        val id = try { DocumentsContract.getTreeDocumentId(Uri.parse(p.folder)) } catch (_: IllegalArgumentException) { return p.folder }
        val path = id.substringAfter(':').split('/').filter { it != "" }
        val start = when (id.substringBefore(':')) {
            "primary" -> listOf(L("Phone", "Κινητό"))
            "home" -> listOf(L("Phone", "Κινητό"), "Documents")          // Android 10's shortcut to that folder
            else -> listOf(L("SD card", "Κάρτα SD"))
        }
        return (start + path).joinToString(" / ")
    }

    private fun size(c: Context, u: Uri, told: Long): Long {
        if (told >= 0) return told
        try { c.contentResolver.openAssetFileDescriptor(u, "r")?.use { if (it.length >= 0) return it.length } } catch (_: IOException) {}
        // some apps don't say how long a file is: count it
        return c.contentResolver.openInputStream(u)?.use { s -> val b = ByteArray(65536); var n = 0L; while (true) { val k = s.read(b); if (k < 0) break; n += k }; n } ?: throw IOException("No content")
    }

    /** Other apps may only hand over their own files, never something from inside this app. */
    fun allowed(c: Context, u: Uri) = u.scheme == ContentResolver.SCHEME_CONTENT && u.authority?.substringAfterLast('@')?.startsWith(c.packageName) == false

    fun files(c: Context, uris: List<Uri>): List<Item> {
        val used = HashSet<String>()
        return uris.filter { allowed(c, it) }.mapNotNull { u ->
            try {
                var name = ""
                var size = -1L
                var time = 0L
                c.contentResolver.query(u, null, null, null, null)?.use {
                    if (it.moveToFirst()) {
                        fun col(n: String) = it.getColumnIndex(n).takeIf { i -> i >= 0 && !it.isNull(i) }
                        col(OpenableColumns.DISPLAY_NAME)?.let { i -> name = it.getString(i) }
                        col(OpenableColumns.SIZE)?.let { i -> size = it.getLong(i) }
                        col(Document.COLUMN_LAST_MODIFIED)?.let { i -> time = it.getLong(i) } ?: col(MediaStore.MediaColumns.DATE_MODIFIED)?.let { i -> time = it.getLong(i) * 1000 }
                    }
                }
                if (name == "") name = (u.lastPathSegment ?: "file").substringAfterLast('/')
                name = Names.safeName(name)
                if ('.' !in name) MimeTypeMap.getSingleton().getExtensionFromMimeType(c.contentResolver.getType(u))?.let { name += ".$it" }
                val final = generateSequence(1) { it + 1 }.map { Names.numbered(name, it) }.first { used.add(it.lowercase()) }
                Item(final, size(c, u, if (size > 0) size else -1), time) { c.contentResolver.openInputStream(u) ?: throw IOException("No content") }
            } catch (e: Exception) { Log.write("Can't read a chosen file: $e"); null }
        }
    }

    fun folder(c: Context, tree: Uri): List<Item> {
        val list = ArrayList<Item>()
        val cr = c.contentResolver
        fun walk(id: String, rel: String, depth: Int) {
            val before = list.size
            if (depth < 60) cr.query(DocumentsContract.buildChildDocumentsUriUsingTree(tree, id), arrayOf(Document.COLUMN_DOCUMENT_ID, Document.COLUMN_DISPLAY_NAME, Document.COLUMN_MIME_TYPE, Document.COLUMN_SIZE, Document.COLUMN_LAST_MODIFIED), null, null, null)?.use {
                while (it.moveToNext()) {
                    if (list.size > Node.MAX_ITEMS) throw ProtocolException("toomany")
                    val child = it.getString(0)
                    val path = rel + "/" + Names.safeName(it.getString(1) ?: continue)
                    if (it.getString(2) == Document.MIME_TYPE_DIR) walk(child, path, depth + 1)
                    else { val u = DocumentsContract.buildDocumentUriUsingTree(tree, child); list.add(Item(path, it.getLong(3), it.getLong(4)) { cr.openInputStream(u) ?: throw IOException("No content") }) }
                }
            }
            if (list.size == before) list.add(Item(rel, 0, 0, true))
        }
        val id = DocumentsContract.getTreeDocumentId(tree)
        val name = Names.safeName(cr.query(DocumentsContract.buildDocumentUriUsingTree(tree, id), arrayOf(Document.COLUMN_DISPLAY_NAME), null, null, null)?.use { if (it.moveToFirst()) it.getString(0) else null } ?: "Folder")
        walk(id, name, 0)
        return list
    }
}
