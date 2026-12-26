package com.polemarxos.fileleap

import android.content.Context
import android.content.Intent
import android.net.Uri
import android.provider.Settings
import androidx.core.content.FileProvider
import com.polemarxos.fileleap.core.hex
import com.polemarxos.fileleap.core.unB64
import java.io.File
import java.io.IOException
import java.net.HttpURLConnection
import java.net.URL
import java.security.GeneralSecurityException
import java.security.KeyFactory
import java.security.MessageDigest
import java.security.Signature
import java.security.spec.X509EncodedKeySpec

/** Finds a newer release on GitHub. The same rules as Updater.vb: only a signed list of checksums for that version counts. */
object Updater {
    private const val PAGE = "https://github.com/polemarxos/FileLeap/releases"
    private const val APK = "FileLeap.apk"
    const val KEY = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEd9tzjnfjHlxLz0P9lU+MW6Fbn9Qv2JNZB0X53cyINH6x7+aW7nuk6xxwmTcjVtOK4Y3+SIeApsvZ9wFhnc4rAw=="

    fun versionFrom(url: String?): String? = Regex("https://github\\.com/polemarxos/FileLeap/releases/tag/(\\d{1,5}\\.\\d{1,5}\\.\\d{1,5})", RegexOption.IGNORE_CASE).matchEntire(url ?: "")?.groupValues?.get(1)

    fun isNewer(a: String, b: String): Boolean {
        val x = a.split('.').map { it.toIntOrNull() ?: 0 }
        val y = b.split('.').map { it.toIntOrNull() ?: 0 }
        for (i in 0..2) { val d = x.getOrElse(i) { 0 } - y.getOrElse(i) { 0 }; if (d != 0) return d > 0 }
        return false
    }

    private fun open(url: String, follow: Boolean) = (URL(url).openConnection() as HttpURLConnection).apply { instanceFollowRedirects = follow; connectTimeout = 15_000; readTimeout = 30_000 }

    /** A newer version, or null. Not on the main thread. */
    fun newer(): String? = latest()?.takeIf { isNewer(it, BuildConfig.VERSION_NAME) }

    /** The newest version on GitHub. */
    fun latest(): String? {
        val c = open("$PAGE/latest", false)
        try {
            if (c.responseCode !in 300..399) throw IOException("HTTP ${c.responseCode}")
            return versionFrom(c.getHeaderField("Location")) ?: throw IOException("Unexpected answer: " + c.getHeaderField("Location"))
        } finally { c.disconnect() }
    }

    fun hashFor(sums: ByteArray, signature: ByteArray, key: String, version: String, file: String): String {
        val ok = try {
            Signature.getInstance("SHA256withECDSA").run { initVerify(KeyFactory.getInstance("EC").generatePublic(X509EncodedKeySpec(unB64(key)))); update(sums); verify(signature) }
        } catch (e: GeneralSecurityException) { false }
        if (!ok) throw IOException(L("The signature of this release is not valid, so it is not installed.", "Η υπογραφή αυτής της έκδοσης δεν είναι έγκυρη, γι' αυτό δεν εγκαθίσταται."))
        val lines = String(sums, Charsets.UTF_8).replace("\r", "").split('\n')
        if (lines[0] != "# FileLeap $version") throw IOException("The signed list is for another version")
        return lines.firstNotNullOfOrNull { Regex("([0-9a-f]{64}) [ *](.+)").matchEntire(it)?.takeIf { m -> m.groupValues[2] == file }?.groupValues?.get(1) } ?: throw IOException("$file is not in the signed list")
    }

    private fun small(url: String): ByteArray { val c = open(url, true); try { if (c.responseCode != 200) throw IOException("HTTP ${c.responseCode}"); return c.inputStream.use { it.readNBytes(100_000) } } finally { c.disconnect() } }
    private fun java.io.InputStream.readNBytes(max: Int): ByteArray { val o = java.io.ByteArrayOutputStream(); val b = ByteArray(8192); while (o.size() < max) { val n = read(b); if (n < 0) break; o.write(b, 0, n) }; return o.toByteArray() }

    /** Downloads and checks. Not on the main thread. */
    fun download(ctx: Context, version: String, progress: (Int) -> Unit): File {
        val base = "$PAGE/download/$version/"
        val expected = hashFor(small(base + "SHA256SUMS.txt"), small(base + "SHA256SUMS.txt.sig"), KEY, version, APK)
        val dir = File(ctx.cacheDir, "update").apply { deleteRecursively(); mkdirs() }
        val f = File(dir, APK)
        val md = MessageDigest.getInstance("SHA-256")
        val c = open(base + APK, true)
        try {
            if (c.responseCode != 200) throw IOException("HTTP ${c.responseCode}")
            val total = c.contentLengthLong
            var done = 0L
            c.inputStream.use { i -> f.outputStream().use { o -> val b = ByteArray(65536); while (true) { val n = i.read(b); if (n < 0) break; o.write(b, 0, n); md.update(b, 0, n); done += n; if (total > 0) progress((done * 100 / total).toInt()) } } }
        } finally { c.disconnect() }
        if (md.digest().hex() != expected) { f.delete(); throw IOException(L("The download is not what was published, so it is not installed.", "Η λήψη δεν είναι αυτή που δημοσιεύτηκε, γι' αυτό δεν εγκαθίσταται.")) }
        return f
    }

    fun canInstall(c: Context) = c.packageManager.canRequestPackageInstalls()
    fun allowIntent(c: Context) = Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES, Uri.parse("package:${c.packageName}"))
    fun installIntent(c: Context, apk: File) = Intent(Intent.ACTION_VIEW).setDataAndType(FileProvider.getUriForFile(c, "${c.packageName}.files", apk), "application/vnd.android.package-archive")
        .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_ACTIVITY_NEW_TASK)
}
