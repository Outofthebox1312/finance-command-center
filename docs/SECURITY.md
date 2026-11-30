# Security design

## Goals
Offline only, genuinely encrypted storage, password-only unlock with no recovery (D3), no plaintext financial data in logs or temp files.

## Key hierarchy
1. At setup the app generates a **random 256-bit database key** (`RandomNumberGenerator`).
2. The password goes through **Argon2id** (libsodium via NSec; 64 MiB, 3 passes, 1 lane; random 16-byte salt) and produces a 256-bit key-encryption key (KEK).
3. The database key is encrypted with **AES-256-GCM** (random 12-byte nonce, 16-byte tag) under the KEK. The vault format version, KDF settings, salt and wrap algorithm are bound in as *associated data*, so editing them in the file makes unlocking fail.
4. `vault.key.json` stores salt, settings, nonce, ciphertext and tag. It never contains the password or the raw key.
5. The database key opens **SQLite3 Multiple Ciphers** with cipher **ChaCha20-Poly1305** (`PRAGMA hexkey`). The whole file is encrypted, including table names, and each page is authenticated.

A wrong password fails the GCM tag check, and the app says "Incorrect password". Changing the password re-wraps the same database key; the database is not re-encrypted.

## Recovery implications
- **No recovery key** (D3). Forgetting the password, or losing `vault.key.json`, makes the data permanently unreadable. Setup says this plainly and requires typing `I UNDERSTAND`.
- Backups (Phase 8) must include both the database and the key file.

## Workbook import
Workbooks are read entirely in memory (no temporary files), with limits of 50 MB, 200,000 rows per sheet and 100 columns. Error messages name the problem and the row/column, never cell contents beyond the single value being explained in the preview. The preview exists only on screen.

## Memory and disk hygiene
- Keys live in `SensitiveBytes` and are zeroed when the session locks or ends.
- Limitation: the password text box holds a .NET `string`, which cannot be wiped from memory. The ViewModels clear their copy after each attempt.
- `temp_store=MEMORY`, `secure_delete=ON`; the WAL file is encrypted too (tested).
- The app writes no logs. .NET's crash-dump writer (`createdump.exe`) is deleted from the published app, and publishing fails if it is present, so no memory dump with financial data can be written.

## Network
The app makes no network requests. Automated tests fail if any app assembly, or any shipped third-party assembly (Microsoft.Data.Sqlite, SQLitePCLRaw, NSec, CommunityToolkit.Mvvm), references `System.Net.Http`, `System.Net.Sockets`, `System.Net.WebClient`, `System.Net.Requests`, WebSockets, Quic, Mail or HttpListener. The Inter font is embedded in the app (no online fonts). Avalonia's Linux/macOS platform assemblies, which use sockets, are not shipped, and publishing fails if they are present. Reviewed exception (D36): Avalonia's IDE-previewer assemblies ship because Avalonia's controls link to them; they only connect when a developer's design tool launches the app, and our code is tested never to reference them.

## Online demo
The browser demo (D35) has **no encryption and no storage**: it keeps a made-up password in browser memory only, shows a permanent warning banner, and must never be used with real financial data.

## Dependencies and licences
| Component | Licence | Native parts |
|---|---|---|
| SQLite3 Multiple Ciphers (SQLite3MC.PCLRaw.bundle 2.7.1) | MIT | `sqlite3mc.dll` (win-x64) |
| libsodium 1.0.22 via NSec.Cryptography 26.4.0 | ISC / MIT | `libsodium.dll` |
| Microsoft.Data.Sqlite.Core 10.0.15 | MIT | (none) |
| CommunityToolkit.Mvvm 8.4.2 | MIT | (none) |
| ClosedXML 0.105.1 (+ DocumentFormat.OpenXml, ExcelNumberFormat, RBush, ClosedXML.Parser) | MIT | (none) |
| SixLabors.Fonts 1.0.0 (via ClosedXML) | Apache-2.0 | (none) |
| Avalonia 12.2 (+ SkiaSharp, HarfBuzzSharp) | MIT | `libSkiaSharp.dll`, `libHarfBuzzSharp.dll` |

Windows DPAPI is **not** used: the password alone protects the key, as D3 requires.
