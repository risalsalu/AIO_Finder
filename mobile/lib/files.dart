import 'dart:convert';
import 'dart:typed_data';
import 'core.dart';

Future<void> saveDocument(
  Api api,
  String title,
  String body,
  String name,
  String format,
) async {
  if (format == 'pdf') {
    final bytes = await device.invokeMethod<Uint8List>('createPdf', {
      'title': title,
      'body': body,
    });
    if (bytes == null) {
      throw ApiFailure('Could not create this PDF. Try a text export.');
    }
    await api.saveBytes('$name.pdf', 'application/pdf', bytes);
  } else if (format == 'html') {
    const escape = HtmlEscape();
    final html =
        '<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>${escape.convert(title)}</title><style>body{font:16px/1.6 system-ui;margin:32px;max-width:900px}h1{color:#173f38}pre{font:inherit;white-space:pre-wrap;overflow-wrap:anywhere}</style><h1>${escape.convert(title)}</h1><pre>${escape.convert(body)}</pre></html>';
    await api.saveBytes('$name.html', 'text/html', utf8.encode(html));
  } else {
    await api.saveBytes(
      '$name.txt',
      'text/plain',
      utf8.encode('$title\n\n$body'),
    );
  }
}
