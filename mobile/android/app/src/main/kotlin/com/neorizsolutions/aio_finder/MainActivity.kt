package com.neorizsolutions.aio_finder

import android.Manifest
import android.app.Activity
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import io.flutter.embedding.android.FlutterActivity
import io.flutter.embedding.engine.FlutterEngine
import io.flutter.plugin.common.MethodChannel

class MainActivity : FlutterActivity() {
    private var saveResult: MethodChannel.Result? = null
    private var saveBytes: ByteArray? = null
    private var locationResult: MethodChannel.Result? = null

    override fun configureFlutterEngine(flutterEngine: FlutterEngine) {
        super.configureFlutterEngine(flutterEngine)
        MethodChannel(flutterEngine.dartExecutor.binaryMessenger, "com.neorizsolutions.aio_finder/device")
            .setMethodCallHandler { call, result ->
                when (call.method) {
                    "createPdf" -> {
                        val title = (call.argument<String>("title") ?: "AIO LeadFlow").take(200)
                        val body = (call.argument<String>("body") ?: "").take(300000)
                        Thread {
                            try {
                                val document = android.graphics.pdf.PdfDocument()
                                val paint = android.text.TextPaint(android.graphics.Paint.ANTI_ALIAS_FLAG).apply {
                                    textSize = 11f
                                    color = android.graphics.Color.rgb(28, 46, 42)
                                }
                                val paragraphs = (title + "\n\n" + body).split("\n")
                                var pageNumber = 1
                                var page = document.startPage(android.graphics.pdf.PdfDocument.PageInfo.Builder(595,842,pageNumber).create())
                                var top = 38f
                                for (paragraph in paragraphs) {
                                    val layout = android.text.StaticLayout.Builder.obtain(paragraph,0,paragraph.length,paint,519)
                                        .setAlignment(android.text.Layout.Alignment.ALIGN_NORMAL).setIncludePad(false).setLineSpacing(3f,1f).build()
                                    // Draw line by line so even long wrapped paragraphs paginate correctly.
                                    for (line in 0 until layout.lineCount) {
                                        val height = layout.getLineBottom(line) - layout.getLineTop(line)
                                        if (top + height > 804) {
                                            document.finishPage(page)
                                            pageNumber++
                                            page = document.startPage(android.graphics.pdf.PdfDocument.PageInfo.Builder(595,842,pageNumber).create())
                                            top = 38f
                                        }
                                        page.canvas.save()
                                        page.canvas.clipRect(38f, top, 557f, top + height)
                                        page.canvas.translate(38f,top-layout.getLineTop(line))
                                        layout.draw(page.canvas)
                                        page.canvas.restore()
                                        top += height
                                    }
                                    top += 5f
                                }
                                document.finishPage(page)
                                val output = java.io.ByteArrayOutputStream()
                                document.writeTo(output)
                                document.close()
                                val bytes = output.toByteArray()
                                runOnUiThread { result.success(bytes) }
                            } catch (e: Exception) {
                                runOnUiThread { result.error("pdf_failed","Could not create this PDF",null) }
                            }
                        }.start()
                    }

                    "saveFile" -> {
                        val bytes = call.argument<ByteArray>("bytes")
                        if (bytes == null || bytes.size > 25 * 1024 * 1024) {
                            result.error("invalid_file", "File must be under 25 MB", null)
                        } else if (saveResult != null) {
                            result.error("busy", "A save dialog is already open", null)
                        } else {
                            val name = (call.argument<String>("name") ?: "aio-export")
                                .replace(Regex("[^a-zA-Z0-9._ -]"), "_").take(150).ifBlank { "aio-export" }
                            val mime = call.argument<String>("mime")?.substringBefore(';') ?: "application/octet-stream"
                            saveResult = result
                            saveBytes = bytes
                            try {
                                startActivityForResult(Intent(Intent.ACTION_CREATE_DOCUMENT).apply {
                                    addCategory(Intent.CATEGORY_OPENABLE)
                                    type = mime
                                    putExtra(Intent.EXTRA_TITLE, name)
                                }, 4101)
                            } catch (e: Exception) {
                                saveResult = null; saveBytes = null
                                result.error("no_picker", "No file saving app is installed", null)
                            }
                        }
                    }
                    "openExternal" -> {
                        try {
                            val uri = Uri.parse(call.argument<String>("url") ?: "")
                            if (uri.scheme !in setOf("https", "http", "tel", "mailto", "whatsapp", "geo")) {
                                result.error("unsupported", "Unsupported link", null)
                            } else {
                                val action = when (uri.scheme) { "tel" -> Intent.ACTION_DIAL; "mailto" -> Intent.ACTION_SENDTO; else -> Intent.ACTION_VIEW }
                                startActivity(Intent(action, uri)); result.success(true)
                            }
                        } catch (e: Exception) { result.error("no_app", "No app is available for this link", null) }
                    }
                    "requestLocation" -> {
                        if (checkSelfPermission(Manifest.permission.ACCESS_COARSE_LOCATION) == PackageManager.PERMISSION_GRANTED) {
                            result.success(true)
                        } else if (locationResult != null) { result.success(false) }
                        else {
                            locationResult = result
                            requestPermissions(arrayOf(Manifest.permission.ACCESS_FINE_LOCATION, Manifest.permission.ACCESS_COARSE_LOCATION), 4102)
                        }
                    }
                    else -> result.notImplemented()
                }
            }
    }

    @Deprecated("Android callback used for Storage Access Framework")
    override fun onActivityResult(requestCode: Int, resultCode: Int, data: Intent?) {
        super.onActivityResult(requestCode, resultCode, data)
        if (requestCode != 4101) return
        val result = saveResult ?: return
        val bytes = saveBytes
        saveResult = null; saveBytes = null
        if (resultCode != Activity.RESULT_OK || data?.data == null || bytes == null) {
            result.success(false); return
        }
        Thread {
            try {
                val stream = contentResolver.openOutputStream(data.data!!) ?: throw IllegalStateException("File cannot be opened")
                stream.use { it.write(bytes) }
                runOnUiThread { result.success(true) }
            } catch (e: Exception) { runOnUiThread { result.error("save_failed", "Could not write the selected file", null) } }
        }.start()
    }

    override fun onRequestPermissionsResult(requestCode: Int, permissions: Array<out String>, grantResults: IntArray) {
        super.onRequestPermissionsResult(requestCode, permissions, grantResults)
        if (requestCode == 4102) {
            val allowed = grantResults.any { it == PackageManager.PERMISSION_GRANTED }
            locationResult?.success(allowed); locationResult = null
        }
    }
}
