# Gives source files a BOM and CRLF, as Windows PowerShell and csc need. Arguments: folders.
import pathlib, sys
for folder in sys.argv[1:]:
    for p in pathlib.Path(folder).rglob('*'):
        if p.suffix in ('.cs', '.ps1', '.psd1') or p.name.endswith('.cs.txt'):
            t = p.read_text(encoding='utf-8-sig').replace('\r\n', '\n').replace('\n', '\r\n')
            p.write_bytes(b'\xef\xbb\xbf' + t.encode())
