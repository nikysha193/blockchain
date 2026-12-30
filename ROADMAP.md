# ROADMAP.md — Secure Documents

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


## Обновление 29.12.2026

Этап 1 в работе. Локальные изменения beta.2 обнаружены во всех четырёх файлах и дополнены. Сборки и изолированный интеграционный тест пройдены. Подробности и оставшиеся проверки приведены в TODO.md. Тег не создан. Перед beta.3 проверить браузерный сценарий и восстановление после неопределённого COMMIT.

Актуальность: 29.12.2026. План согласован в переписке после отчёта учителя. Номера beta.2–beta.9, RC и stable — предложенная последовательность, не опубликованные релизы. Проверить Git прежде чем назначать новые номера. TODO.md — детальная рабочая очередь. Все пункты школьного ספר / מחברת пока исключены из активной разработки.

## 1. История версий

| Версия | Содержание | Статус/доказательство |
|---|---|---|
| v1.0.0 | Регистрация и вход через HTTP application API между Client и Server, PostgreSQL/BCrypt | Ранняя история из тетрадей; тег в показанном списке не подтверждён (список был обрезан pager). |
| v1.1.0 | Собственный TCP Socket + length prefix + UTF-8 JSON, порт 6000; вместо HTTP между двумя процессами | Тег показан. |
| v1.2.0 | Remember Me и Cookie Authentication, работа Blazor | Тег показан. |
| v1.3.0 | 3-step Forgot Password с временным кодом в консоли | 2e88b26 Add Forgot Password recovery flow. Настоящая почта отсутствует. |
| v1.4.0 | Session Token для TCP, cookie/claim через одноразовый LoginTicket | 9a626b2 Add session token authentication. Ранние PDF описывают эту версию. |
| v1.5.0 | Dashboard для авторизованного пользователя, меню аккаунта | 4b46af7 Add authenticated dashboard and account navigation. Account/Settings ещё не реализованы. |
| v1.6.0 | Основной цикл: Send/Inbox/Sent/History, AES-GCM, SHA-256, .enc storage, DB, blockchain SENT/VERIFIED, download | 592c004 feat: complete secure document transfer core. Пользователь подтвердил работающее скачивание. Стабильная функциональная точка возврата, НЕ production security. |
| v1.7.0-beta.1 | Local AI document security analysis (Ollama/Qwen3) | Проверено локально, подробности в начале файла. |
| v1.7.0-beta.2 | Server Concurrency & Stability | Проверено локально, подробности в начале файла. |
| v1.7.0-beta.3 | Secure Transport | Проверено локально, подробности в начале файла. |
| v1.7.0-beta.4 | Session Security | Проверено локально, подробности в начале файла. |
| v1.7.0-beta.5 | Authentication Security | Проверено локально, подробности в начале файла. |
| v1.7.0-beta.6 | Architecture Refactoring | Проверено локально, подробности в начале файла. |
| v1.7.0-beta.7 | Document Management (DELETE/Blockchain) | Проверено локально, подробности в начале файла. |
| v1.7.0-beta.8 | AI Integration | Проверено локально, подробности в начале файла. |
| v1.7.0-beta.9 | User Experience (Account/Settings/Email) | Проверено локально, внешнее письмо ожидает проверки |
| v1.7.0-rc.1 | Release Candidate: regression, clean install | План |
| v1.7.0 | Stable | Только при прохождении критериев ниже. |

В beta.1 версия была 1.6.0, локально обновлена до 1.7.0-beta.2. Согласовать Version с выпускаемым релизом перед tag, не менять net9.0. Если новые крупные изменения выйдут за рамки этого цикла, обсудить следующий minor (например 1.8.0), не наращивать beta бесконечно. Не менять теги прошлого.

## 2. Подготовка (этап 0)

- [x] Проверен Git (main, clean, up to date на 29.12); commit 94f7044/tag beta.1.
- [x] Архив текущего HEAD получен и проверен.
- [x] Server и ClientCSharp успешно собраны у автора (EnableProjectDataOnBuild=false).
- [x] Ollama CLI и анализ в интерфейсе проверены; зафиксированы LOW вместо HIGH и сырые значения в output.
- [x] pg_dump backup создан и оглавление pg_restore --list читается; полное восстановление не проверялось.
- [ ] Подтвердить отдельный backup Documents + master key и согласованность по времени с БД; автор не прислал результаты. Не загружать их в Git/чат. Перед миграциями делать свежий согласованный backup.
- [x] Сверить рабочее состояние в Codex, включая установку beta.2, вновь проверить сборку и diff.

## 3. Этап 1 — beta.2: многопоточность/стабильность (текущий)

**Зачем:** учитель требует multi-client и использование Thread/Task.Run; один зависший клиент не должен блокировать сервер. Обязательное требование коммуникации и OS. Подготовленный патч уже реализует часть задач, но не доказал работоспособность.

**Пути:** Server/Network/ServerSocket.cs, Server/Auth/SessionStore.cs, Server/Api/ApiHandler.cs, ClientCSharp/Auth/LoginTicketStore.cs, дополнительно ClientSocket.cs/тесты по необходимости.

- [x] Сверить четыре замены с рабочими файлами. Если уже установлены — не перезаписывать.
- [x] Task.Run per client, bounded SemaphoreSlim (предложено 50), reliable accept loop / dispose/release, timeout idle (30s) и разумные total deadlines; timeout/cancellation на обеих сторонах. Loopback до TLS.
- [x] ConcurrentDictionary и atomic consume ticket; recovery operations gate; проверить другие shared mutable state и гонки в PostgreSQL/status/chain.
- [x] Проверка действительного token сразу по metadata до записи/приёма body, согласованная реакция клиента при отказе. Уточнить протокол upload preflight, проверить лимиты и частичный I/O. Не ломать старые функции из-за раннего закрытия socket.
- [x] Обеспечить сохранение committed .enc при потере ответа, cleanup uncommitted partial files, recovery при неопределённом результате commit. Защита от concurrent mark_verified и duplicate blocks должна быть до включения параллельности.
- [x] Проверка сборок, два независимых клиента одновременно, idle client, interrupted upload, параллельная отправка/проверка/сессии/цепочка, regression функций и unsuccessful auth.
- [ ] Commit, tag beta.2, push/merge в main после проверок и разрешения. Подойдёт `feat: support concurrent TCP clients and network timeouts`. Дополнительный файл/правка вне исходного ZIP обоснованы результатами ревью, не делать beta.2 «готовой» только по наличию Task.Run.

**Готово когда:** сессии и журнал согласованы при одновременных действиях, один зависший клиент не блокирует остальных, разрыв не оставляет битых данных, права работают, оба build и тесты пройдены.

## 4. Этап 2 — beta.3: TLS Secure Transport

**Зачем:** AES ciphertext сейчас передаётся вместе с ключом, а login/password/sessionToken идут в открытом TCP. На текущем клиенте трафик локален, но сервер baseline слушает Any; внешний доступ оставляем закрытым до TLS. Учитель требует шифровать транспорт.

**Решение:** стандартный SslStream (не придумывать RSA/DH protocol), Socket -> NetworkStream -> SslStream. Сертификат сервера (dev self-signed или доверенный) с private key вне Git, строгая validation (предложено SHA-256 pin / thumbprint доверенного сертификата или доверенная CA+hostname/назначение/срок), управляемая конфигурация. Никакого callback возвращающего true на любой сертификат. Не путать server TLS auth с пользовательским token или обязательным mTLS — mutual cert auth пока не согласована. Согласовать как безопасно provision/rotate pin. TLS для всех 12 команд и обоих binary frames; сохранить big-endian framing и limits. Отдельно защитить Browser->Blazor HTTPS в необходимых окружениях.
- [x] Сертификаты и конфигурация, .gitignore/local secret store, TLS handshake/timeout/validation; отказ от plaintext и bad cert.
- [x] Адаптировать обе стороны и helpers, error handling, несовместимая версия клиента даёт понятное сообщение (не fallback на открытый TCP).
- [x] Проверить login/register, recovery, отправку/скачивание/history, параллельные клиенты, packet capture на тестовых данных; отсутствие открытых паролей/token/AES key в трафике; демонстрация отказа bad/expired cert.
- [x] README setup. Commit/tag beta.3.

**Готово когда:** конфиденциальный authenticated channel с проверкой server identity, нет silent downgrade, старое document encryption продолжает работать. E2EE/private recipient key wrapping — отдельно, только при необходимости/согласовании.

## 5. Этап 3 — beta.4: Session Security

**Решения из плана:** CSPRNG 32 bytes token, срок действия (в отчёте пример 30 минут; согласовать idle/absolute, RememberMe), отзыв при Logout, политика одного активного session на account (новый login отзывает предыдущий) предложена, не обязательная политика учителя. Предлагаемая persistence: DB sessions с хешами токенов, user ID, issued/expires/revoked, atomic single-session policy; либо явный re-login при restart. Подтвердить модель с автором перед реализацией, но не оставлять вечную cookie с мёртвым backend session.
- [ ] LoginTicket TTL/cleanup/bounded; корректное one-time consume. Backend session validity по всем защищённым actions. Cookie security/expiry/Remember Me/SignalR auth state after revoke; stale cookie -> login и разумное сообщение.
- [x] logout command -> RemoveSession/revoke server-side -> SignOut cookie; HTTP POST + antiforgery; UI обновить все logout links. Password reset/change отзывает сессии.
- [x] DownloadTicket owner UserId + session, expiry atomic consume; посторонний/старый token не может скачать или испортить ticket владельца.
- [x] Replay после TLS: requestId уникален, UTC timestamp bounded skew (учитель предлагает 30s); atomic server-side dedup scoped to auth session/action, ограниченный TTL/store, idempotency для state-changing send/verify/delete, корректный retry при потерянном response. Timestamp alone недостаточно; украденный новый token не нейтрализуется nonce.
- [ ] Тесты old/wrong/expired/revoked/restart/duplicate login, CSRF logout, cross-user tickets, duplicate requests, параллельные действия и регрессии. Commit/tag beta.4.

## 6. Этап 4 — beta.5: Authentication Security

**Предложенная политика (проверить удобство и безопасность):** 5 неудачных login -> блокировка 5 мин, 429; 3 неверных попытки восстановления -> код уничтожается (в одном месте отчёта 5, security review 3, выбрали 3), TTL 10 минут. CSPRNG уже есть; FixedTimeEquals для безопасного сравнения в reset. Серверная min password 8 — прежний предложенный минимум; разумно выбрать более длинный пароль по актуальным рекомендациям и согласовать с UX, не допустить BCrypt 72-byte truncation/огромных запросов; согласовать все формы.
- [x] Rate limit/account+source, fairness/неограниченные словари, атомарность, TTL/cooldown, дешёвый отказ до BCrypt, не создавать DoS через lockout; избегать enumeration по ответам/таймингу.
- [x] Recovery issuance cooldown/attempt cap, код защищён на хранении, без plaintext logs; consume one-time atomically, revoke sessions после смены пароля, корректная проверка email uniqueness/case. В dev временный безопасный механизм тестового mail provider, не печатать код в production. Настоящая отправка email в beta.9.
- [x] Проверить registration/reset/login с неверными входами, lock expiry, code retry/expired/use twice, concurrent reset/reissue, после reset старый password/token не работают; приоритет безопасности над косметикой. Commit/tag beta.5.

## 7. Этап 5 — beta.6: Architecture Refactoring

Разделение ApiHandler God-class (SQL, auth, blockchain, recovery, documents). Делать малыми переносами с regression и сохранением wire contract, не переписывать все файлы одновременно.
- [x] UserRepository, DocumentRepository, BlockchainService; AuthService, PasswordResetService, DocumentService по мере необходимости. ApiHandler остаётся dispatch/response composition. Shared DTOs (возможно общий небольшой проект моделей, если оправдан). Общие validation/protocol constants. Dependency injection/constructor ownership.
- [ ] Контролируемые DB connections/transactions/resource cleanup, обработка исключений и безопасные логи. Убрать повторяющиеся DTO из Razor, не смешивать UI state с SQL.
- [x] Добавить тесты на изолированные сервисы, сохранение совместимости старых данных/crypto/chain. Commit/tag beta.6.

## 8. Этап 6 — beta.7: Document Management / реальный DELETE / Blockchain

Обязательное условие CRUD. Учитель в вопросе к защите просит удаление document_transfer + .enc только получателем, с сохранением blockchain consistency. Это важнее косметики.
- [x] Получить настоящее DDL; спроектировать reversible migration. Текущая FK blockchain_blocks.transfer_id -> document_transfers и History JOIN запрещают наивный DELETE или CASCADE. Сохранить оригинальный transferId/hash/timestamp/block hashes и доступ участника к истории после удаления (отдельный immutable transfer audit snapshot/tombstone с metadata+ACL либо эквивалент, не удалять blocks). Не переписывать hash formula существующих блоков.
- [x] Server action delete_document, authorization receiverId (sender/third-party cannot), подтверждение UI и ясная семантика Sent: удаляется ли передача для обеих сторон, что остаётся в истории. Domain transaction + audit action DELETED + настоящий DELETE; внешний filesystem не ACID вместе с PostgreSQL — безопасный quarantine/pending cleanup/worker и идемпотентность, согласовать crash recovery. Не утверждать, что физическое удаление гарантирует secure erase SSD.
- [x] Защита от racing download/verify/delete, транзакционная проверка статуса/ownership. Mark_verified: серверная верификация GCM+SHA-256 сохранённого ciphertext с доступным защищённым ключом (сервер может это сделать), не доверять client claim; фиксировать корректную семантику события (не доказывает, что получатель прочитал документ). Сделать idempotent.
- [ ] Tests old-chain integrity, new DELETED, history participant visibility, unauthorized/duplicate deletion, failure during cleanup, concurrent download/delete, corrupted file/block. Без реальных пользовательских данных. Commit/tag beta.7.

## 9. Этап 7 — beta.8: AI Integration

- [x] Исправить наблюдённые LOW вместо HIGH и leakage detectedData. Неизвестная/сбойная классификация не равно LOW; строго нормализованные категории, значения не сохранять. Правила high-risk independent от LLM. Проверить prompts и structured schema, extraction bounds, timeout/cancellation, outdated file analysis.
- [x] HIGH — явное подтверждение; MEDIUM предупреждение; LOW обычная отправка. Если анализ выполняется — дождаться или явно продолжить без него (status записать). Привязать результат к выбранному файлу; подмена не использует старое подтверждение.
- [x] Persist documentType/sensitivity/detectedCategories/status (при необходимости model version/confirmation) в DB migration, show in Sent/Inbox, translation of labels. AI не блокирует основной безопасный путь при отключении сервиса без понятной альтернативы; поддерживаемые file types указаны. Для политики, обязательной на уровне защиты, server-side trusted enforcement.
- [x] Tests benign vs sensitive, synthetic data with fictional disclaimer, unknown/malformed JSON, document prompt injection, disabled Ollama, unsupported/PDF, size caps, selecting file B while A анализируется, categories only, persistence/recipient UI. Commit/tag beta.8.

## 10. Этап 8 — beta.9: User Experience / Account, Settings, Email

- [x] Account: показать данные текущего пользователя, изменить пароль через проверку текущего и revoke sessions; остальные изменения профиля согласовать.
- [x] Settings: Language en/ru/he (RTL) и light/dark, сохранить preferences, доступ через account side menu; logout корректно после смены.
- [ ] Реальная доставка reset code через безопасно конфигурируемый email provider (SMTP или другой, стоимость/провайдер согласовать). Не хранить SMTP пароль в Git, не логировать код; тестовый mail sink, обработка отказа и нейтральный ответ.
- [ ] Единый стиль и понятные ошибки Send/Inbox/Sent/History, проверка файлов, локализация всего нового (не только CSS). Дизайн главной/волна отложены; вернуться только при явном запросе/свободном времени после основных требований. Commit/tag beta.9.

## 11. Этап 9 — RC и стабильная версия

- [ ] Remove unused template files Counter, Weather, NavMenu, Server.http, OpenAPI package после dependency check; убрать жёсткие user-specific paths; comments English/Hebrew.
- [ ] Технический README (архитектура, требования, .NET9/PostgreSQL/Ollama, migrations, example config без секретов, сертификат setup, запуск/ports, backups, tests, ограничения, прозрачные security claims); reproducible clean setup (не школьная тетрадь).
- [ ] Зафиксировать версии, .gitignore, migration/init scripts, test results. Проверить отсутствие секретов в tracked/staged files, configs/master/cert/docs/backups outside Git; dependency review.
- [ ] Провести весь чеклист TODO; test install on clean DB + isolated copies; verify restore, recovery, end-to-end demo. Никаких выдуманных PASS или процентов.
- [ ] RC v1.7.0-rc.1, пользователь проверяет. Стабильный v1.7.0 только после полного regression и обязательных критериев. main синхронизирована для учителя.
- [ ] После технического завершения, если автор попросит, вернуться к школьному ספר הפרויקט и дизайн-финализации; это отдельный workstream, не путать с README.

## 12. Definition of Done перед защитой

1. E2E регистрация 2 accounts → send encrypted → inbox verify → download byte-identical → sent/history, включая AI и backup/restart policy.
2. Доказательство concurrent connections/Task.Run, bounded resource use, interruptions/timeouts; нет race, лишних blocks и orphan file при штатных отказах.
3. TLS authenticated transport (без открытых passwords/tokens/keys) и строгие credentials/cert handling.
4. Авторизация, timeout/revocation, brute-force/replay mitigations, cross-user denied, password recovery real or honestly documented feature; no plaintext secret leak.
5. CRUD с настоящим DELETE (DB и файл), корректная hash chain и private history.
6. Понятный UI и обработка ошибок, обязательные школьные требования закрыты; AI статус честный и влияет на процесс.
7. Код разделён, сборка/тесты повторяемы, tag/commit/main подтверждены, автор может объяснить Socket framing/BCrypt/AES/SHA/Blockchain/AI. Не обещать production-ready/E2EE/immutable ledger.
