# TODO.md — рабочая очередь и тесты

## v1.7.0-beta.9 · 30.12.2026

Добавлены личный кабинет и сохранение языка и темы в PostgreSQL. Для смены пароля требуется текущий пароль, сессия отзывается. Миграция 006_preferences.sql проверена в отдельном кластере. Tests/Run.ps1 -WithOllama прошёл, включая два профиля Edge, мобильную ширину настроек, русский и иврит с RTL, все маршруты, подтверждение HIGH и его сброс при замене документа. Локальный транспорт почты проверен с тестовым письмом. Внешняя доставка SMTP ожидает конфигурацию и тестовый адрес. Это локальная beta.


## v1.7.0-beta.8 · 29.12.2026

Tests/Run.ps1 -WithOllama прошёл на qwen3:1.7b. Синтетические паспорт и счёт дали HIGH. Проверены некорректная схема и неизвестные значения, ограничение DOCX, отмена, отсутствие модели через тестовый обработчик, принудительное подтверждение в Edge для неподдерживаемого формата, запись и чтение категорий. 005_analysis.sql хранит только разрешённые коды. Модель советует, сервер ей не доверяет. Данные свыше 4 МиБ или 12 000 символов не получают автоматический LOW.

При смене файла отменяется предыдущий анализ. Полноценная проверка OCR, PDF и произвольных языков не заявлена.


## v1.7.0-beta.7 · 29.12.2026

004_audit.sql заменяет FK к передаче независимой историей transfer_audit. DELETE доступен только получателю. Передача исчезает из Inbox и Sent, имя и участники остаются в истории. Событие DELETED и очередь удаления файла фиксируются одной транзакцией. Обработчик повторяет удаление при старте и раз в минуту. Перед VERIFIED сервер проверяет размер, GCM и SHA-256. Сборка и полный тест на отдельном кластере прошли, включая повреждённый файл, изменение блока, отказ посторонним, параллельное удаление и подтверждение, повтор после удержания файла, приватную историю и удаление в Edge.

Миграция рабочей базы не запускалась. До отката используйте согласованную резервную копию. Физическое стирание данных с носителя не гарантируется.


## v1.7.0-beta.6 · 29.12.2026

ApiHandler распределяет команды. UserRepository, AuthService, PasswordResetService, DocumentRepository, DocumentService и BlockchainService разделены. Общие модели ответа вынесены из Razor в ClientCSharp/Network/Responses.cs. SessionGuard обновляет состояние открытых защищённых вкладок. Формула хеша сохранена. Сборки без предупреждений, Tests/Run.ps1 прошёл после переноса моделей.

Следующая миграция должна заменить каскадную связь на независимую историю.


## v1.7.0-beta.5 · 29.12.2026

Проверены границы BCrypt, дубликаты, пять ошибок и восстановление входа через пять минут, повторная выдача кода через минуту, три общие попытки, истечение через десять минут, одноразовость и смена пароля. Доставка проверена через тестовый обработчик. Добавлены режимы локального почтового каталога и SMTP с STARTTLS. Сборки и полный предыдущий набор Tests/Run.ps1 прошли.

Ограничители действуют в одном процессе. Доставка до внешнего ящика ещё не проверена.


## v1.7.0-beta.4 · 29.12.2026

По решению автора одна активная сессия хранится в PostgreSQL. Срок 30 минут, с «Запомнить меня» до 7 дней. Миграция 002_sessions.sql протестирована на отдельной базе. Сборки и Tests/Run.ps1 прошли, включая новый экземпляр хранилища, повторный вход, отзыв при выходе и сбросе пароля, чужой билет, повтор requestId, просроченное время, POST и antiforgery в Edge. Все проверки TLS и передачи повторены.

Открытые вкладки требуют дополнительной проверки обновления состояния. Рабочая БД не мигрировала.


## v1.7.0-beta.3 · 29.12.2026

Протокол всех команд переведён на SslStream с закреплением SHA-256 самоподписанного сертификата localhost. Скрипт Setup-Tls.ps1 и README.md описывают установку и смену. Порт доступен только локально. Сборки и Tests/Run.ps1 прошли, включая отказ открытого TCP, неверного отпечатка, имени и срока, запись байтов под TLS на синтетическом сообщении, проверку двух браузерных профилей и регрессии beta.2. Браузерный тест использует HTTP на loopback и отдельный тестовый сертификат для TCP. Личное хранилище сертификатов пользователя не настраивалось.

Следующий этап — срок сессий, отзыв, проверка билетов и защита от повторов.


## v1.7.0-beta.2 · 29.12.2026

Сборка обоих проектов и Tests/Run.ps1 прошли. Два отдельных профиля Edge вошли, отправили, проверили и скачали синтетический файл через Blazor, повторная ссылка дала 404. PostgreSQL 17 в отдельном кластере. Проверены конкурирующий сброс, прерывание загрузки, параллельные клиенты и VERIFIED. При имитации потери ответа после настоящих COMMIT и ROLLBACK сервер проверил запись под блокировкой на новом соединении. При недоступности БД файл сохраняется до ручной сверки. Тесты не меняют рабочую БД. Объём очереди расшифрованных файлов ограничен 128 МиБ и 256 билетами. Сведения ниже о незавершённых проверках beta.2 относятся к предыдущему состоянию.

Далее TLS на обоих концах. Задачи вне тестового контура остаются открыты, включая проверку восстановления отдельной копии и ресурсных ограничений. Доставка кода пока проверена только с тестовым получателем. Консольный вывод секретов удалён.


## Проверка 29.12.2026 на main после 94f7044

Обе сборки .NET SDK 9.0.200 без ошибок и предупреждений. Выбран номер сборки 1.7.0-beta.2. Обнаружены три резервных .enc и файл ключа, согласованность и восстановление не проверялись.

Из корня в PowerShell запустить dotnet restore Tests и затем .\Tests\Run.ps1. Нужны PostgreSQL 17 и .NET 9. Путь к bin можно задать параметром -Bin. Скрипт создаёт отдельный временный кластер с минимальной схемой, случайным паролем и портом. Тест запускает ServerSocket и ClientSocket в одном процессе через настоящий TCP с временным хранилищем и случайным ключом в памяти.

PASS — одноразовый билет, 60 параллельных запросов при простаивающем соединении, неверные кадры и JSON, конкурирующие регистрации, отказ до чтения тела, недопустимое имя, несовпадение длин, обрыв загрузки, три параллельные передачи, права отправителя, расшифровка и сравнение байтов, 16 подтверждений с одним VERIFIED и валидной цепочкой, сохранение файла при закрытии до чтения ответа, Sent и Inbox. Простой 30 с и общий срок 35 с в тесте с медленной передачей прошли. В обычном режиме общий срок 120 с.

Открыты проверки двух браузеров, восстановления реального дампа, сбоя связи именно с БД при COMMIT, отмены долгих SQL-запросов, нагрузки по памяти и лимитов билетов, конкурентного восстановления пароля и повторов запроса. До TLS оставить loopback. Остальные пункты ниже сохраняют исходный план.

Последний известный статус: 29.12.2026. [x] — есть подтверждение; [ ] — открыто или не подтверждено. При входе Codex сначала обновить по реальному Git/diff. ID задач стабильны для обсуждения. Не удалять пункт, пока он не закрыт доказательством или явно отложен. Приоритеты: P0 блокирует обязательную часть/целостность, P1 безопасность и функциональность, P2 поддерживаемость/UX. Источник каждого блока указан; детали архитектуры в PROJECT_CONTEXT, последовательность в ROADMAP.

## 0. Стартовое состояние / резервные копии

- [x] PRE-01: main clean/up to date; commit 94f7044 / v1.7.0-beta.1 (в момент терминального вывода).
- [x] PRE-02: snapshot beta.1 получен; builds Server + ClientCSharp успешны у автора.
- [x] PRE-03: Ollama AI test на синтетическом документе показал анализ, но неверный LOW и вывод значений; перенесено в AI-01/02.
- [x] PRE-04: PostgreSQL custom backup в Downloads (13311 bytes), pg_restore --list успешен, три таблицы + sequences/indexes/FK.
- [ ] PRE-05 P0: проверить факт отдельного backup Server/Storage/Documents и %LOCALAPPDATA%/SecureDocuments/server-master.key; сервер/клиент остановлены, backup и БД согласованы. Не читать/выводить master key; защищённое локальное хранение. Перед изменением DB сделать новую копию. Проверять `Test-Path`/размеры, не содержимое. Старый dump отдельно от файлов; наличие backup не равно restore test.
- [x] PRE-06 P0: git status/diff/log/tag, сверка текущего кода. Beta.2 ZIP был отправлен, но установка/компиляция/commit не подтверждены. Проверить четыре пути и реальные изменения. Никаких force overwrite.
- [x] PRE-07: builds + smoke текущего состояния. Если MSB4062 C# Dev Kit, в PowerShell $env:EnableProjectDataOnBuild = "false"; не менять SDK/framework из-за сбоя.
- [x] PRE-08: устаревшая <Version>1.6.0</Version> в Server.csproj и ClientCSharp.csproj; обновить на точную beta-версию после проверки, согласовать tagging.
- [ ] PRE-09: подготовить отдельную тестовую БД/fixture и отдельные тестовые папку хранения/ключ, не изменять/удалять реальную БД/документы ради destructive тестов. Получить schema-only DDL без данных, сохранить migration baseline без secrets. Реальный restore в изолированную тестовую среду. Не выполнять автоматический restore поверх действующей DB.
- [ ] PRE-10: убедиться, что config для БД не отслеживается; проверить историю/Git ignore безопасно. Не копировать реальные credentials из старых PDF/архивов. Ротация при реальном/подозреваемом раскрытии (не переписывать Git без отдельного решения).

## 1. beta.2 — P0 concurrency / OS / DoS (отчёт стр. 1–6)

Ветка работы текущая. Запланированный патч не считается завершённым. Ниже фактические уже предложенные изменения и проверочные дополнения.

- [x] CON-01 ServerSocket.StartAsync: Task.Run per socket; не await HandleClientAsync в accept loop; 50 connections SemaphoreSlim (настроить), слот освобождается finally; корректная обработка AcceptAsync, закрытие/dispose. Проверить resource lifecycle, cancellation/shutdown, очередь backlog и отказ при перегрузке. Не считать 50 клиентов проверенными без нагрузочного теста.
- [x] CON-02 SessionStore ConcurrentDictionary; LoginTicketStore atomic TryRemove; DownloadTicketStore уже ConcurrentDictionary в beta.1 (не переписывать только для коллекции); recoveryCodes тоже concurrent, но бизнес-операции требуют атомарности. Патч вводит recoveryGate (временно serializes recovery actions). Проверить гонки и отсутствие deadlock.
- [x] CON-03 Socket IO cancellation (патч 30 sec per SendAsync/ReceiveAsync); добавить ограничение total operation/connection deadline, чтобы slow-trickle не держал слот бесконечно, и client-side connect/send/receive timeout + cancellation. Подобрать лимиты для 25/100 MiB и локальной машины; не считать Socket.ReceiveTimeout достаточным для async.
- [x] CON-04 preauth в HandleSendDocumentAsync до бинарной длины и записи на диск: ApiHandler.IsSessionValid (патч), далее поздняя авторизация в DB insertion. Проверять receiver metadata/hash/length до ресурсов, повторно session validity у commit. Если сервер отклоняет upload раньше, текущий client всё ещё пишет body; согласовать preflight (JSON ready/error -> body -> final response) или robust response handling; синхронно менять обе стороны, не допускать protocol mismatch/hang.
- [x] CON-05 beta.2 bind IPAddress.Loopback, client уже loopback. Не выставлять наружу до beta.3. Browser dev listening отдельно.
- [x] CON-06 transferCommitted flag, partial file cleanup; stop deleting .enc after COMMIT success and response disconnect. Аудит ошибок неопределённого outcome COMMIT, cancellation в DB/FS, orphan recovery, status/correct error response. Не удалять по untrusted path. Не логировать message payload/password/key.
- [x] CON-07 race: MarkVerifiedAsync SELECT текущего status выполняется до transaction, UPDATE без условия currentStatus -> concurrent calls способны добавить два VERIFIED. Сделать idempotent row lock/conditional update с блоком только при первой успешной смене state; сохранить transaction и LOCK TABLE chain. Проверить порядок locks/rollback и повтор mark_verified. Не откладывать риск, открытый самой параллельностью.
- [ ] CON-08 duplicate concurrent register, status Downloaded/Verified, send/download/verify history; DB unique constraints/transactions, разумные ответы; проверить shared key protector read-only, socket/file ownership. Ограничить память (50× большие файлы/JSON/Blazor buffers), CPU BCrypt, DB pool, ticket store.
- [ ] CON-09 input validation: malformed action/root, negative/zero/oversized frame, invalid Base64/nonce/tag/hash, mismatch ciphertext/original size (AES-GCM ciphertext той же длины), receiver existence, file type/size policy (UI 25 MiB vs server 100 MiB), unsafe filenames/device names. Параметризация SQL. Результат 400/401/404 вместо generic 500 где уместно; resource release.
- [x] CON-10 reproducible concurrent/timeout tests: см. TEST-NET. Проверить full regression. Commit/tag beta.2 после фактических результатов и согласования. Update roadmap checklist.

## 2. beta.3 — P0 TLS / MITM (отчёт стр. 2–6)

- [x] TLS-01: define config server host/port, cert load and generation instructions (private key excluded from Git), trusted CA/hostname or securely distributed SHA256 certificate pin. Strict server-auth TLS; no accept-all callback, no plaintext fallback. Key storage/access/rotation plan; dev self-signed allowed safely.
- [x] TLS-02: NetworkStream+SslStream on both sides; AuthenticateAsServerAsync/AuthenticateAsClientAsync and cancellation; encryption before any app data including login. Adapt frame helpers to stream partial I/O; preserve protocol and length caps; test all three ClientSocket public send/download paths. Proper dispose leaveOpen semantics.
- [x] TLS-03: TLS versions secure, validation wrong/unknown/expired/pin mismatch, disconnect/timeout; demonstrate traffic capture local/test only (no private production data). Document that browser HTTPS is separate and master AES key/server access means not E2EE. Never recommend custom crypto protocol over vetted TLS without justified requirement.
- [ ] TLS-04: before any LAN deployment verify listener config/firewall and certificate validation; while local keep loopback. No accepting Any for convenience. Optional recipient RSA/ECDH key-wrap/E2EE considered separately (not agreed core scope).
- [x] TLS-05: update run README/protocol and build+test; tag beta.3.

## 3. beta.4 — P1 sessions, authorization, replay, Web (отчёт стр. 5–6)

- [x] SES-01 replace GUID session token with cryptographic 32-byte random (RNG), safe encoding and hashed persistence if using DB; use immutable session identity and expiry, cleanup bounded. Login tickets RNG/TTL/cleanup also. Avoid logging/persisting raw tokens.
- [x] SES-02 policy agreement: proposed one active session per UserId, new login invalidates previous; concurrent login atomic. Choose and enforce idle/absolute expiry (example 30 min) + RememberMe. DB persistence with hashed tokens or explicit clean reauthentication on restart. Cookie and backend session must not diverge indefinitely. Tests for old token/restart/revoke.
- [x] SES-03 add server logout action calling RemoveSession/revocation; revoke all sessions on password reset/change; /auth/logout move GET->POST with antiforgery, cookie SignOut, update Dashboard links/other pages; stale auth circuit gets consistent UI redirect. Logout backend first when possible; handle server unavailable without falsely claiming token invalidated.
- [x] SES-04 /auth/login one-time ticket via GET is existing bridge to cookie; expiration, no referrer/cache leakage, avoid session fixation/login CSRF (review ticket issuance/binding); unreachable/invalid ticket redirects correctly, not register loop. Secure/SameSite/HttpOnly/HTTPS settings appropriate to local dev and deployment. Review auth requirements for all routes/endpoints and Blazor circuit.
- [x] SES-05 DownloadTicket attach UserId+session; /download verify owner and current backend session before atomic consume; unauthorized caller must not invalidate owner's ticket. Enforce 5-min TTL/cleanup/per-user/global memory budget, no-store and safe content disposition; unrelated users/no cookie/wrong token blocked. Preserve endpoint CreateTicket/TryTakeTicket consistent signature in Inbox and Program.cs.
- [x] SES-06 actions authorization everywhere (get_users/inbox/sent/history/send/download/mark_verified/delete/future account/settings); receiver/sender identity always from authenticated server token. No access via guessed transferId. Validate on read/write and handle race with revocation/delete.
- [x] SES-07 replay after TLS: authenticated requestId + timestamp validation (teacher example 30s skew); atomic cache/DB uniqueness/idempotency for state-changing operations, bound memory and cleanup. Retry with same requestId after response loss should return original result or safe conflict, not duplicate transfer/block. Replay of old timestamp or reused requestId rejected per policy; don't claim defense against stolen token if attacker can issue fresh IDs. TLS replay considerations, no early-data for mutations if relevant.
- [x] SES-08 test cookie/backend token lifecycle, duplicate login, password change/restart, logout CSRF, unauthorized download, replay and concurrency. Tag beta.4.

## 4. beta.5 — P1 login & recovery security (отчёт стр. 4–6)

- [ ] AUTH-01 LoginAsync: atomic rate limit/backoff/temporary lock, proposed 5 failures/5 minutes, JSON status 429. Limit by normalized identity/source appropriately, bounded cleanup, distributed/persistent consideration depending deployment. Avoid exposing registered user and soft account-lock DoS; validate before expensive BCrypt.
- [x] AUTH-02 reset request: cryptographic unpredictable six-digit code already generated; 10-min expiration, issuance cooldown/rate limit, neutral response about existence, don't log real email/code in production. Safe dev mail sink if email not configured.
- [x] AUTH-03 VerifyResetCode and ForgotPasswordResetAsync share atomic 3 wrong attempts per code (security report recommends 3, summary says 5; choose 3), FixedTimeEquals on comparable fixed-length representation, expiry and single use, race between reissue/verify/reset. Store code protected (e.g. keyed hash for short code) with TTL and attempts. Do not release success to two simultaneous resets. Current gate only protects single process.
- [x] AUTH-04 registration and reset server-side validation; earlier agreed suggested 8 chars minimum (baseline reset 6 / register missing). Review appropriate min length, BCrypt byte limit and maximum input size, support password manager paste, clear error. Prevent duplicate/case ambiguity of usernames/emails, align client validation and DB constraints; safely migrate existing accounts and do not reveal identities. BCrypt work factor/security config review; don't hash with raw SHA-256.
- [x] AUTH-05 revoke sessions after successful password reset/change; email delivery stage beta.9; test failures, attempt limits/cooldown/expired code/used code/mismatch, concurrency, neutral response, old password/token denied.
- [x] AUTH-06 test SQL params and error redaction; test with synthetic users only. Tag beta.5.

## 5. beta.6 — P1 architecture / code quality

- [x] ARCH-01 extract UserRepository, DocumentRepository from ApiHandler SQL responsibilities, preserve parameterization/transactions.
- [x] ARCH-02 BlockchainService / DocumentService, preserve old block digest formula/version and locking. Add PasswordResetService, AuthService, routing-only handler.
- [x] ARCH-03 DTOs shared across Razor and socket/server contract where justified; avoid duplicates of SocketResponse / download/user/document/history models; typed serializers, validate input schema; no gratuitous multi-project complexity.
- [ ] ARCH-04 eliminate silent catches (especially download status update, file cleanup), safe structured logs; separate user-facing errors vs debug data; no tokens/key/PII or reset code; resource disposal/cancellation. Validate account behavior with DI lifetimes (singleton stores, scoped AppState).
- [x] ARCH-05 unit/integration tests and small refactors with functional regression after each step; teacher must see user understands class responsibilities. Tag beta.6.

## 6. beta.7 — P0 CRUD DELETE + Blockchain / P1 verification

- [x] DOC-01 inspect actual DDL (schema-only) for FK blockchain_blocks -> document_transfers, constraints/indexes/timestamps; model actual deletion semantics. Migration must preserve existing chain/hash formula/transfer ID/history ACL. Consider independent audit transfer snapshots with sender/receiver and minimal file name/hash, adjust FK and history join. Do not cascade-delete blocks, do not mutate previous_hash or block_hash to cover deletion.
- [x] DOC-02 user/receiver only delete_document, UI confirm. Decide what sender sees after receiver deletes; history DELETED stays visible only to participants. Actual SQL DELETE from document_transfers and removal of encrypted storage file. Authorize in transaction and lock/serialize against concurrent operations. Untrusted name never used to select file.
- [x] DOC-03 Filesystem/DB consistency: plan quarantine or pending-deletion/outbox, transaction for audit+SQL mutation, recover missing/partial cleanup idempotently. Failed operation must not lose file while metadata needs it; committed deletion with FS failure must be discoverable/retryable. Clean rollback/error reporting. No DB restore on production without express consent.
- [x] DOC-04 add DELETED to hash-linked ledger and test chain verification on old+new events after DELETE; existing chain private history preserved. Do not record raw document secrets/keys; minimal immutable audit snapshot and privacy implications. Centralized ledger has no external anchor; optional signed anchors later if desired, not mandatory.
- [x] DOC-05 mark_verified server-side decrypt/validate tag/hash of stored data, compare expected hash, check original file size and receiver authorization, then atomically update/append once. Avoid trusting a bare client confirmation. Clarify event represents verified stored content/operation, not actual user's reading. Consider streaming and memory limits within GCM library constraints.
- [ ] DOC-06 file policies: harmonize limits and actual content vs extension where possible, no arbitrary file execution, guard ZIP extraction for AI, filenames sanitized and header-safe, download safe MIME/no-store; test unauthorized/oversize/malformed/hash/tag/file corruption.
- [x] DOC-07 tests deletion receiver vs sender/third party, repeated deletion, download/verify race, chain integrity and privacy, crash/retry, orphan cleanup. Actual DB DELETE demonstrates CRUD. Tag beta.7.

## 7. beta.8 — AI P1 (отчёт AI partial + runtime result)

- [x] AI-01 test 29.12 synthetic file got LOW in spite of passport/bank account. Investigate truncation/schema/LLM instruction and default NormalizeSensitivity->LOW. LOW only when supported successful analysis; UNKNOWN/UNSUPPORTED/ERROR/NOT_ANALYZED states for failure. Add deterministic minimum sensitivity rules for sensitive categories and false-negative tests; disclaimer "fictional" not reason to lower risk. Do not treat LLM as authoritative security control.
- [x] AI-02 result contains raw sensitive values although prompt asks only categories. Strict enum/allowlist for category codes, clamp lengths/counts/type/recommendation to safe output; no names/passports/accounts/emails/passwords or freeform content from doc in DB/log/UI beyond intended file. Treat model output and document contents as untrusted, defend prompt injection and avoid rendering raw HTML. Safe generic recommendation localized.
- [x] AI-03 parse API response strictly; valid JSON schema, missing/invalid/extra fields handled conservatively (no default to safe), status distinction. Version model/config if saved; timeouts, cancel on file change/dispose/navigation, tie analysis result/confirmation to file identity/hash/generation. Use bounded extraction (first 12k chars, avoid reading entire huge files and unbounded ZIP expansion, limit XML) and handle .rtf/text/docx; PDF/image OCR optional only if resources/time and asked.
- [x] AI-04 no sending while pending unless explicit informed skip; HIGH confirmation, MEDIUM warning, LOW ordinary, unavailable/unsupported explicit continue-without-analysis option with honest status. CanSend and handlers agree, file B cannot inherit A's confirmation. If direct TCP client bypasses advisory AI it must not affect core auth/crypto; decide whether strict business confirmation requires trusted backend validation.
- [x] AI-05 DB migration save category/status/documentType/sensitivity (and useful audit metadata, not raw data), update DTO and Send/Inbox/Sent UI. Ensure recipient sees permitted metadata without exposing more than needed. AI remains local Ollama qwen3:1.7b.
- [x] AI-06 test Ollama unavailable/slow/cancelled, malformed JSON, hidden PII after truncation, prompt injections, benign vs highly sensitive, fake placeholders, unsupported types/large docx, concurrency new file, save/reload/recipient categories, no private values in DB/network logs. Tag beta.8.

## 8. beta.9 — UX P2, user-facing functions

- [x] UX-01 implement Account (current user data, password change with authentication + session revoke). OpenAccount currently empty; don't accidentally expose other users.
- [x] UX-02 Settings (OpenSettings empty): en/ru/he natural phrasing incl RTL, light/dark, persist preferences; account menu opens sideways. Preserve Login/Register, dashboard and route menu.
- [ ] UX-03 real email for Forgot Password; choose provider considering free/local dev/test mode and availability, no paid external integration without user agreement. Secret storage, rate limits, error handling, neutral messages, code deliver only authorized channel. Console reset code is demo only, remove in real deployment.
- [ ] UX-04 unify Send/Inbox/Sent/History UI, meaningful responsive sizes, useful labels, status feedback, validation and errors in all languages. Do not make new pages look like generic desktop/app; user wants credible website.
- [ ] UX-05 DEFERRED (explicit): only when requested, refine home design wave/gradient, eliminate white scroll overscroll/cutoff, correct icon/card size and container glow, corner positioning; original reference images may need reupload. Do not slow core release. Avoid making a pixel-exact promise without reference and browser testing.
- [x] UX-06 regression of routes /login /register /dashboard /send /inbox /sent /history /forgot-password and account/settings/logout, wrong cookie/session restart, 3 languages and RTL, theme, mobile/desktop. Tag beta.9.

## 9. RC / final cleanup — P1/P2

- [ ] FIN-01 analyse dependencies then remove Counter, Weather, NavMenu unused template and Server.http/OpenAPI (if unused), unused CSS/resources carefully. Replace user-specific paths (teacher mentioned папку конкретного пользователя) with relative/config paths; don't touch actual personal files.
- [ ] FIN-02 README for clean install (.NET9, PostgreSQL, schema/migrations/init, certificate/pin setup, appsettings.example.json with placeholders, Ollama setup, run order, ports, safe configuration, backup/restore, limitations), developer test commands. Comments English/Hebrew where needed, no giant explanatory Russian comments in final code if teacher wants readable.
- [ ] FIN-03 security review .gitignore: bin/obj, server config, encrypted storage, master keys, certificates/private key files, env files, DB dumps/backups, logs, test data/real docs, model files; also check config dev files and Git history without printing secrets. Avoid committing local .vscode machine settings unnecessarily. Review NuGet vulnerabilities/compatibility after versions verified.
- [ ] FIN-04 clean DB migration and backup/restore test (isolated); end-to-end demo log, code quality, no runtime errors; update project context and version metadata. Verify main includes checked releases and GitHub remote up to date. Tag RC, then stable only after tests.
- [ ] FIN-05 deferred school book (ספר / מחברת): do not edit now. Keep teacher report for later. Technical diagrams/test evidence may be generated for project operation, not as current school book task. Revisit separately with author.

## 10. Regression & acceptance checklist (not yet run unless marked)

Use synthetic test accounts and docs, isolated DB and storage for corruption/load/deletion. Build logs alone are not tests. Record date, commit, scenario, expected vs actual, PASS/FAIL/SKIP (why). Test scripts should have bounded time and clean up only their own fixtures. Do not generate real PII.

### TEST-AUTH
- [x] Registration normal, duplicate username/email, missing/invalid fields and server-side min/max; database hashes not plaintext.
- [x] Login correct/wrong password, username casing per policy; bounded brute force and lockout expiration; response not revealing account existence.
- [ ] Forgot password request/verify/reset, code expiry, 3 failed attempts, reissue/cooldown, reuse denial, concurrent reset, actual/test mail. Password update BCrypt, old creds/sessions rejected.
- [ ] RememberMe on/off; cookie lifetime and server expiry; restart behavior; duplicate login; logout POST + antiforgery, old token explicitly rejected even with valid old cookie; no cookie auth bypass.
- [ ] Concurrent create/get/remove sessions, same login ticket many requests -> at most one consume, expiry and owner semantics.

### TEST-NET (beta.2 mandatory)
- [x] Two independent legitimate connections while one socket idle: second request succeeds before first is closed/timed out. Test both browsers/clients with separate sessions, e.g. normal + private browser. A local loopback test client can connect and send nothing for timeout verification; don't execute external network tests.
- [x] Idle socket closed after ~30s configured I/O timeout; trickle case hits overall deadline; accept loop remains live. Many bounded concurrent test connections, slots released on cancellation/disconnect.
- [x] Send partial frame header/body, invalid JSON/action/negative length/1MiB+ JSON/100MiB+ files; safe reject, no huge allocations/hang; malformed metadata invalid credentials before .enc file creation.
- [x] Interrupt upload midway, no orphan partial data and server continues; lost response after DB commit doesn't delete stored file. Retry/idempotency. Verify upload rejected before body works on actual ClientSocket without unhandled exception.
- [x] Simultaneous valid uploads, simultaneous verify same document -> no duplicate VERIFIED / inconsistent chain, parallel history/read/download, consistent status; DB transaction/locks correct.
- [x] TLS handshake valid, wrong cert/host/pin/expiry rejected; plaintext rejected, no downgrade; test data traffic not readable; disconnect/timeout; concurrent TLS clients.
- [x] Replay identical state-changing requestId/timestamp rejected or idempotent; stale/out-of-window/invalid timestamp, different legitimate request accepted, cross-session isolation.

### TEST-DOC
- [x] Two test users A/B register/login; A gets recipients, chooses test file; send -> .enc created under server-generated name + transfer row + SENT.
- [x] Sender Sent, receiver Inbox; a third account cannot discover/download/mark_verified/delete via guessed ID. UserId server-derived, not client metadata.
- [x] Receiver Open & Verify -> download ciphertext and metadata, AES-GCM succeeds, SHA-256 equals original, server-side verification once, VERIFIED block and proper statuses. Actual browser download byte-identical; no raw document persisted server-side.
- [ ] Download ticket usable once within TTL by correct owner/session; wrong owner doesn't consume valid ticket, expired/revoked/unknown fails; direct endpoint without cookie blocked; original filename sane.
- [x] Tamper one byte ciphertext/tag or wrong nonce/key on copy; fails securely, no Verified or usable download. Tamper one block/hash/previous_hash in isolated DB and ValidateBlockchainAsync fails; restore fixture.
- [x] Verify chain global when private view only own transfer events; concurrent appends, unchanged historical block formula; duplicate verify safe.
- [x] SQL injection test with ordinary malicious-looking string in synthetic username rejected by parameterized query; path traversal filename does not escape storage; malformed JSON returns safe status and no stacktrace.
- [x] DELETE receiver confirm -> DB transfer DELETE + storage removal or documented pending cleanup, DELETED block preserved, chain valid; sender/third party denied, repeat harmless, ACL history after deletion, failure recovery.
- [ ] Boundary file sizes/length mismatch/corrupted upload, two files with same original name do not overwrite. UI supports expected limits. No secret values in logs, tracking, AI DB metadata, temp files.

### TEST-AI
- [x] Earlier beta.1 AI reachable on actual Send (.txt) / analysis completed (NOT classification/metadata privacy pass).
- [x] Simple synthetic non-sensitive and sensitive examples; passport/bank/password/ID with fictional disclaimer escalated even if model deviates; labels safe categories, no values in persisted data.
- [x] HIGH requires explicit confirm, LOW/MEDIUM paths as agreed; no send while pending without explicit skip. File change cancels/stale result discarded.
- [x] Disabled Ollama, network timeout, malformed/missing JSON, unsupported image/PDF, empty text, Unicode/RTL, large text and zip bomb fixtures; valid UNKNOWN/ERROR status and usable secure send policy.
- [x] DB result saved and appears to permissible users in Inbox/Sent, no data leakage via model or configuration.

### TEST-UI / CLEAN INSTALL
- [x] Login ↔ Register ↔ Forgot Password links, dashboard account menu and logout/login, no dead-end/404, Account and Settings functionality.
- [ ] en/ru/he translations and RTL (reading order), Light/Dark, responsive no clipped controls; keyboard access and meaningful errors; existing design intact.
- [ ] Both projects build with actual SDK; app starts cleanly from documented configuration; migrations on clean/test copy work; backup restored together with proper master key/storage (isolated); dependency/secret checks; release main/tag status confirmed.
- [ ] Defense rehearsal: architecture/why raw TCP plus TLS, demonstrate two concurrent clients and idle/interrupt behavior, two users full encrypted document flow and DB event changes, actual authorized DELETE and verify chain, BCrypt vs SHA-256 vs AES, TCP handshake vs UDP, auth/logout/replay protections, AI risk and limitations.
