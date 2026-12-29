using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Security.Cryptography;
using System.Text.Json;
using Npgsql;
using Server.Auth;
using Server.Security;

namespace Server.Api;

public class ApiHandler
{
    private readonly string connectionString;

    // Хранилище активных Session Token.
    internal readonly SessionStore sessionStore;

    private readonly ServerKeyProtector keyProtector;


    // ==========================================
    // PASSWORD RESET CODES
    // ==========================================

    // Здесь временно хранятся коды
    // восстановления пароля.
    //
    // Email -> данные о коде.
    private readonly ConcurrentDictionary<
        string,
        PasswordResetData
    > resetCodes =
        new(StringComparer.OrdinalIgnoreCase);


    public ApiHandler(string connectionString, ServerKeyProtector? protector = null)
    {
        this.connectionString = connectionString;
        sessionStore = new SessionStore(connectionString);
        keyProtector = protector ?? new ServerKeyProtector();
    }

    public async Task<bool> CanSendToAsync(string token, int receiverId, CancellationToken cancellation)
    {
        var sender = await sessionStore.FindAsync(token);
        if (sender == null || sender.UserId == receiverId)
            return false;

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellation);
        await using var command = new NpgsqlCommand(
            "SELECT EXISTS (SELECT 1 FROM users WHERE id = @id)", connection);
        command.Parameters.AddWithValue("id", receiverId);
        return await command.ExecuteScalarAsync(cancellation) is true;
    }


    internal Func<NpgsqlTransaction, Task> CommitUpload { get; set; } = tx => tx.CommitAsync();
    internal Action<string, string>? DeliverReset { get; set; }

    public async Task<int?> ResolveUploadAsync(string storedName)
    {
        // A pending INSERT holds ROW EXCLUSIVE until the outcome is final.
        // Take the conflicting lock before the lookup in a fresh READ COMMITTED snapshot.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(timeout.Token);
        await using var tx = await connection.BeginTransactionAsync(timeout.Token);
        await using var barrier = new NpgsqlCommand("LOCK TABLE document_transfers IN SHARE MODE", connection, tx);
        await barrier.ExecuteNonQueryAsync(timeout.Token);
        await using var query = new NpgsqlCommand(
            "SELECT id FROM document_transfers WHERE stored_file_name = @name", connection, tx);
        query.Parameters.AddWithValue("name", storedName);
        return await query.ExecuteScalarAsync(timeout.Token) as int?;
    }


    // ==========================================
    // ACTION HANDLER
    // ==========================================

    private readonly SemaphoreSlim recoveryGate = new(1, 1);

    public async Task<string> HandleAsync(
        string action,
        JsonElement data
    )
    {
        if (action is "session" or "logout")
        {
            string token = data.GetProperty("sessionToken").GetString() ?? "";
            if (action == "logout")
            {
                await sessionStore.RevokeAsync(token);
                return """{"success":true,"status":200}""";
            }
            var session = await sessionStore.FindAsync(token);
            return session == null ? """{"success":false,"status":401}""" :
                JsonSerializer.Serialize(new { success = true, status = 200, userId = session.UserId });
        }

        if (action == "login")
        {
            return await LoginAsync(data);
        }

        if (action == "register")
        {
            return await RegisterAsync(data);
        }

        if (action == "forgot_password_request")
        {
            await recoveryGate.WaitAsync();
            try
            {
                return await ForgotPasswordRequestAsync(data);
            }
            finally
            {
                recoveryGate.Release();
            }
        }

        if (action == "forgot_password_verify")
        {
            await recoveryGate.WaitAsync();
            try
            {
                return VerifyResetCode(data);
            }
            finally
            {
                recoveryGate.Release();
            }
        }

        if (action == "forgot_password_reset")
        {
            await recoveryGate.WaitAsync();
            try
            {
                return await ForgotPasswordResetAsync(data);
            }
            finally
            {
                recoveryGate.Release();
            }
        }

        if (action == "get_users")
        {
            return await GetUsersAsync(data);
        }

        if (action == "get_inbox")
        {
            return await GetInboxAsync(data);
        }

        if (action == "get_sent")
        {
            return await GetSentAsync(data);
        }

        if (action == "get_history")
        {
            return await GetHistoryAsync(data);
        }

        if (action == "mark_verified")
        {
            return await MarkVerifiedAsync(data);
        }


        return """
        {
            "success": false,
            "status": 400,
            "message": "Unknown action"
        }
        """;
    }


    // ==========================================
    // LOGIN
    // ==========================================

    private async Task<string> LoginAsync(
        JsonElement data
    )
    {
        string username =
            data.GetProperty("username")
                .GetString() ?? "";

        string password =
            data.GetProperty("password")
                .GetString() ?? "";


        username = username.Trim();


        // Проверяем, что поля не пустые.
        if (string.IsNullOrWhiteSpace(username) ||
            string.IsNullOrWhiteSpace(password))
        {
            return """
            {
                "success": false,
                "status": 400,
                "message": "Username and password are required"
            }
            """;
        }


        // Подключаемся к PostgreSQL.
        await using var connection =
            new NpgsqlConnection(
                connectionString
            );

        await connection.OpenAsync();


        // Теперь получаем сразу:
        //
        // 1. ID пользователя
        // 2. Hash его пароля
        string sql = @"
            SELECT id, password_hash
            FROM users
            WHERE username = @username;
        ";


        await using var command =
            new NpgsqlCommand(
                sql,
                connection
            );


        command.Parameters.AddWithValue(
            "username",
            username
        );


        // ExecuteReader нужен,
        // потому что мы получаем несколько значений.
        await using var reader =
            await command.ExecuteReaderAsync();


        // Если ReadAsync вернул false,
        // пользователь не найден.
        if (!await reader.ReadAsync())
        {
            return """
            {
                "success": false,
                "status": 401,
                "message": "Incorrect username or password"
            }
            """;
        }


        // Первая колонка SELECT:
        // id
        int userId =
            reader.GetInt32(0);


        // Вторая колонка SELECT:
        // password_hash
        string passwordHash =
            reader.GetString(1);


        // Проверяем введённый Password
        // с BCrypt Hash из PostgreSQL.
        bool passwordCorrect =
            BCrypt.Net.BCrypt.Verify(
                password,
                passwordHash
            );


        // Пароль неправильный.
        if (!passwordCorrect)
        {
            return """
            {
                "success": false,
                "status": 401,
                "message": "Incorrect username or password"
            }
            """;
        }


        // ======================================
        // CREATE SESSION TOKEN
        // ======================================

        // Login правильный.
        //
        // Server создаёт Token
        // и запоминает:
        //
        // Token -> UserId -> Username
        await reader.CloseAsync();
        bool remember = data.TryGetProperty("rememberMe", out var flag) && flag.ValueKind == JsonValueKind.True;
        var issued = await sessionStore.IssueAsync(connection, userId, passwordHash, remember);
        if (!issued.HasValue) return """{"success":false,"status":401}""";


        // Возвращаем Client:
        //
        // Login successful
        // +
        // Session Token
        return JsonSerializer.Serialize(
            new
            {
                success = true,
                status = 200,
                message = "Login successful",
                sessionToken = issued.Value.Token, expires = issued.Value.Expires, userId
            }
        );
    }


    // ==========================================
    // REGISTER
    // ==========================================

    private async Task<string> RegisterAsync(
        JsonElement data
    )
    {
        string username =
            data.GetProperty("username")
                .GetString() ?? "";

        string email =
            data.GetProperty("email")
                .GetString() ?? "";

        string password =
            data.GetProperty("password")
                .GetString() ?? "";


        username = username.Trim();
        email = email.Trim();


        if (string.IsNullOrWhiteSpace(username) ||
            string.IsNullOrWhiteSpace(email) ||
            string.IsNullOrWhiteSpace(password))
        {
            return """
            {
                "success": false,
                "status": 400,
                "message": "All fields are required"
            }
            """;
        }


        // Пароль превращаем в BCrypt Hash.
        string passwordHash =
            BCrypt.Net.BCrypt.HashPassword(
                password
            );


        await using var connection =
            new NpgsqlConnection(
                connectionString
            );

        await connection.OpenAsync();


        string sql = @"
            INSERT INTO users
                (username, email, password_hash)
            VALUES
                (@username, @email, @passwordHash);
        ";


        await using var command =
            new NpgsqlCommand(
                sql,
                connection
            );


        command.Parameters.AddWithValue(
            "username",
            username
        );

        command.Parameters.AddWithValue(
            "email",
            email
        );

        command.Parameters.AddWithValue(
            "passwordHash",
            passwordHash
        );


        try
        {
            await command.ExecuteNonQueryAsync();


            return """
            {
                "success": true,
                "status": 200,
                "message": "Registration successful"
            }
            """;
        }

        catch (PostgresException exception)
            when (exception.SqlState == "23505")
        {
            return """
            {
                "success": false,
                "status": 409,
                "message": "Username or email already exists"
            }
            """;
        }
    }


    // ==========================================
    // FORGOT PASSWORD
    // STEP 1 - REQUEST CODE
    // ==========================================

    private async Task<string> ForgotPasswordRequestAsync(
        JsonElement data
    )
    {
        string email =
            data.GetProperty("email")
                .GetString() ?? "";


        email = email.Trim();


        if (string.IsNullOrWhiteSpace(email))
        {
            return """
            {
                "success": false,
                "status": 400,
                "message": "Email is required"
            }
            """;
        }


        await using var connection =
            new NpgsqlConnection(
                connectionString
            );

        await connection.OpenAsync();


        string sql = @"
            SELECT id
            FROM users
            WHERE LOWER(email) = LOWER(@email);
        ";


        await using var command =
            new NpgsqlCommand(
                sql,
                connection
            );


        command.Parameters.AddWithValue(
            "email",
            email
        );


        var result =
            await command.ExecuteScalarAsync();


        // Если Email существует,
        // создаём Reset Code.
        if (result != null)
        {
            // Случайный 6-значный код.
            int randomNumber =
                RandomNumberGenerator.GetInt32(
                    100000,
                    1000000
                );


            string resetCode =
                randomNumber.ToString();


            // Код действует 10 минут.
            resetCodes[email] =
                new PasswordResetData
                {
                    Code = resetCode,

                    ExpiresAt =
                        DateTimeOffset.UtcNow
                            .AddMinutes(10)
                };


            DeliverReset?.Invoke(email, resetCode);
        }


        // Не сообщаем,
        // существует Email или нет.
        return """
        {
            "success": true,
            "status": 200,
            "message": "If the email exists, a reset code was created"
        }
        """;
    }


    // ==========================================
    // FORGOT PASSWORD
    // STEP 2 - VERIFY CODE
    // ==========================================

    private string VerifyResetCode(
        JsonElement data
    )
    {
        string email =
            data.GetProperty("email")
                .GetString() ?? "";

        string code =
            data.GetProperty("code")
                .GetString() ?? "";


        email = email.Trim();
        code = code.Trim();


        if (string.IsNullOrWhiteSpace(email) ||
            string.IsNullOrWhiteSpace(code))
        {
            return """
            {
                "success": false,
                "status": 400,
                "message": "Email and code are required"
            }
            """;
        }


        // Ищем Code,
        // который относится к этому Email.
        if (!resetCodes.TryGetValue(
                email,
                out PasswordResetData? resetData
            ))
        {
            return """
            {
                "success": false,
                "status": 400,
                "message": "Invalid reset code"
            }
            """;
        }


        // Проверяем,
        // не закончились ли 10 минут.
        if (DateTimeOffset.UtcNow >
            resetData.ExpiresAt)
        {
            resetCodes.TryRemove(
                email,
                out _
            );


            return """
            {
                "success": false,
                "status": 400,
                "message": "Reset code expired"
            }
            """;
        }


        // Проверяем сам Code.
        if (resetData.Code != code)
        {
            return """
            {
                "success": false,
                "status": 400,
                "message": "Invalid reset code"
            }
            """;
        }


        // Code правильный.
        //
        // Пока его НЕ удаляем,
        // потому что он нужен
        // для Step 3.
        return """
        {
            "success": true,
            "status": 200,
            "message": "Reset code verified"
        }
        """;
    }


    // ==========================================
    // FORGOT PASSWORD
    // STEP 3 - CHANGE PASSWORD
    // ==========================================

    private async Task<string> ForgotPasswordResetAsync(
        JsonElement data
    )
    {
        string email =
            data.GetProperty("email")
                .GetString() ?? "";

        string code =
            data.GetProperty("code")
                .GetString() ?? "";

        string newPassword =
            data.GetProperty("newPassword")
                .GetString() ?? "";


        email = email.Trim();
        code = code.Trim();


        if (string.IsNullOrWhiteSpace(email) ||
            string.IsNullOrWhiteSpace(code) ||
            string.IsNullOrWhiteSpace(newPassword))
        {
            return """
            {
                "success": false,
                "status": 400,
                "message": "All fields are required"
            }
            """;
        }


        if (newPassword.Length < 6)
        {
            return """
            {
                "success": false,
                "status": 400,
                "message": "Password must contain at least 6 characters"
            }
            """;
        }


        // ======================================
        // CHECK RESET CODE AGAIN
        // ======================================

        if (!resetCodes.TryGetValue(
                email,
                out PasswordResetData? resetData
            ))
        {
            return """
            {
                "success": false,
                "status": 400,
                "message": "Invalid reset code"
            }
            """;
        }


        // Проверяем время.
        if (DateTimeOffset.UtcNow >
            resetData.ExpiresAt)
        {
            resetCodes.TryRemove(
                email,
                out _
            );


            return """
            {
                "success": false,
                "status": 400,
                "message": "Reset code expired"
            }
            """;
        }


        // Проверяем Code ещё раз.
        if (resetData.Code != code)
        {
            return """
            {
                "success": false,
                "status": 400,
                "message": "Invalid reset code"
            }
            """;
        }


        // ======================================
        // CREATE NEW PASSWORD HASH
        // ======================================

        string newPasswordHash =
            BCrypt.Net.BCrypt.HashPassword(
                newPassword
            );


        await using var connection =
            new NpgsqlConnection(
                connectionString
            );

        await connection.OpenAsync();


        // ======================================
        // UPDATE DATABASE
        // ======================================

        string sql = @"
            WITH changed AS (
                UPDATE users SET password_hash = @passwordHash
                WHERE LOWER(email) = LOWER(@email) RETURNING id
            ), revoked AS (
                DELETE FROM user_sessions WHERE user_id IN (SELECT id FROM changed)
            ) SELECT count(*) FROM changed;
        ";


        await using var command =
            new NpgsqlCommand(
                sql,
                connection
            );


        command.Parameters.AddWithValue(
            "passwordHash",
            newPasswordHash
        );


        command.Parameters.AddWithValue(
            "email",
            email
        );


        int affectedRows = Convert.ToInt32(await command.ExecuteScalarAsync());


        if (affectedRows == 0)
        {
            resetCodes.TryRemove(
                email,
                out _
            );


            return """
            {
                "success": false,
                "status": 404,
                "message": "User not found"
            }
            """;
        }


        // ======================================
        // DELETE USED CODE
        // ======================================

        // После успешной смены Password
        // Code становится недействительным.
        resetCodes.TryRemove(
            email,
            out _
        );


        return """
        {
            "success": true,
            "status": 200,
            "message": "Password changed successfully"
        }
        """;
    }


    // ==========================================
    // GET USERS
    // ==========================================

    private async Task<string> GetUsersAsync(
        JsonElement data
    )
    {
        string sessionToken =
            GetStringProperty(
                data,
                "sessionToken"
            );

        var currentSession = await sessionStore.FindAsync(sessionToken);
        if (currentSession == null)
        {
            return """
            {
                "success": false,
                "status": 401,
                "message": "Invalid or expired session"
            }
            """;
        }

        await using var connection =
            new NpgsqlConnection(
                connectionString
            );

        await connection.OpenAsync();

        string sql = @"
            SELECT id, username
            FROM users
            WHERE id <> @currentUserId
            ORDER BY username;
        ";

        await using var command =
            new NpgsqlCommand(
                sql,
                connection
            );

        command.Parameters.AddWithValue(
            "currentUserId",
            currentSession.UserId
        );

        await using var reader =
            await command.ExecuteReaderAsync();

        var users =
            new List<object>();

        while (await reader.ReadAsync())
        {
            users.Add(
                new
                {
                    id = reader.GetInt32(0),
                    username = reader.GetString(1)
                }
            );
        }

        return JsonSerializer.Serialize(
            new
            {
                success = true,
                status = 200,
                message = "Users loaded successfully",
                users = users
            }
        );
    }


    // ==========================================
    // CREATE DOCUMENT TRANSFER
    // ==========================================

    public async Task<string> CreateDocumentTransferAsync(
        string sessionToken,
        int receiverId,
        string originalFileName,
        string storedFileName,
        long fileSize,
        string documentHash,
        string aesKey,
        string aesNonce,
        string aesTag,
        Action onCommitStarting,
        CancellationToken cancellation
    )
    {
        var senderSession = await sessionStore.FindAsync(sessionToken);
        if (senderSession == null)
        {
            return """
            {
                "success": false,
                "status": 401,
                "message": "Invalid or expired session"
            }
            """;
        }


        originalFileName =
            originalFileName.Trim();

        storedFileName =
            storedFileName.Trim();

        documentHash =
            documentHash.Trim();

        aesKey =
            aesKey.Trim();

        aesNonce =
            aesNonce.Trim();

        aesTag =
            aesTag.Trim();


        if (receiverId <= 0 ||
            string.IsNullOrWhiteSpace(originalFileName) ||
            string.IsNullOrWhiteSpace(storedFileName) ||
            fileSize <= 0 ||
            string.IsNullOrWhiteSpace(documentHash) ||
            string.IsNullOrWhiteSpace(aesKey) ||
            string.IsNullOrWhiteSpace(aesNonce) ||
            string.IsNullOrWhiteSpace(aesTag))
        {
            return """
            {
                "success": false,
                "status": 400,
                "message": "Document transfer data is incomplete"
            }
            """;
        }


        if (receiverId ==
            senderSession.UserId)
        {
            return """
            {
                "success": false,
                "status": 400,
                "message": "You cannot send a document to yourself"
            }
            """;
        }


        if (!IsSha256Hex(
                documentHash
            ))
        {
            return """
            {
                "success": false,
                "status": 400,
                "message": "Invalid document hash"
            }
            """;
        }


        string protectedAesKey;

        try
        {
            protectedAesKey =
                keyProtector.ProtectKey(
                    aesKey
                );
        }
        catch
        {
            return """
            {
                "success": false,
                "status": 400,
                "message": "Invalid AES key"
            }
            """;
        }


        await using var connection =
            new NpgsqlConnection(
                connectionString
            );

        await connection.OpenAsync();


        // Проверяем получателя ДО transaction.
        string receiverSql = @"
            SELECT EXISTS (
                SELECT 1
                FROM users
                WHERE id = @receiverId
            );
        ";


        await using (
            var receiverCommand =
                new NpgsqlCommand(
                    receiverSql,
                    connection
                )
        )
        {
            receiverCommand.Parameters.AddWithValue(
                "receiverId",
                receiverId
            );


            object? receiverResult =
                await receiverCommand
                    .ExecuteScalarAsync();


            bool receiverExists =
                receiverResult is bool exists &&
                exists;


            if (!receiverExists)
            {
                return """
                {
                    "success": false,
                    "status": 404,
                    "message": "Receiver not found"
                }
                """;
            }
        }


        await using var transaction =
            await connection
                .BeginTransactionAsync();


        try
        {
            string insertSql = @"
                INSERT INTO document_transfers
                (
                    sender_id,
                    receiver_id,
                    original_file_name,
                    stored_file_name,
                    file_size,
                    document_hash,
                    encrypted_aes_key,
                    aes_nonce,
                    aes_tag,
                    status
                )
                VALUES
                (
                    @senderId,
                    @receiverId,
                    @originalFileName,
                    @storedFileName,
                    @fileSize,
                    @documentHash,
                    @encryptedAesKey,
                    @aesNonce,
                    @aesTag,
                    'Sent'
                )
                RETURNING id;
            ";


            await using var insertCommand =
                new NpgsqlCommand(
                    insertSql,
                    connection,
                    transaction
                );


            insertCommand.Parameters.AddWithValue(
                "senderId",
                senderSession.UserId
            );

            insertCommand.Parameters.AddWithValue(
                "receiverId",
                receiverId
            );

            insertCommand.Parameters.AddWithValue(
                "originalFileName",
                originalFileName
            );

            insertCommand.Parameters.AddWithValue(
                "storedFileName",
                storedFileName
            );

            insertCommand.Parameters.AddWithValue(
                "fileSize",
                fileSize
            );

            insertCommand.Parameters.AddWithValue(
                "documentHash",
                documentHash
            );

            insertCommand.Parameters.AddWithValue(
                "encryptedAesKey",
                protectedAesKey
            );

            insertCommand.Parameters.AddWithValue(
                "aesNonce",
                aesNonce
            );

            insertCommand.Parameters.AddWithValue(
                "aesTag",
                aesTag
            );


            object? insertedId =
                await insertCommand
                    .ExecuteScalarAsync();


            if (insertedId == null)
            {
                await transaction
                    .RollbackAsync();

                return """
                {
                    "success": false,
                    "status": 500,
                    "message": "Document transfer could not be saved"
                }
                """;
            }


            int transferId =
                Convert.ToInt32(
                    insertedId
                );


            // Первый Blockchain event:
            // документ был отправлен.
            await AddBlockchainBlockAsync(
                connection,
                transaction,
                transferId,
                documentHash,
                "SENT"
            );


            cancellation.ThrowIfCancellationRequested();
            if (!await SessionStore.LockValidAsync(connection, transaction, sessionToken))
                return """{"success":false,"status":401,"message":"Session expired"}""";

            // A lost COMMIT acknowledgement cannot prove rollback.
            onCommitStarting();
            try
            {
                await CommitUpload(transaction);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Upload commit unconfirmed ({ex.GetType().Name}). Check storage against document_transfers.");
                return """{"success":false,"status":503,"message":"Upload not confirmed. Check Sent before retrying."}""";
            }


            return JsonSerializer.Serialize(
                new
                {
                    success = true,
                    status = 200,
                    message = "Document transfer saved successfully",
                    transferId = transferId
                }
            );
        }

        catch
        {
            try
            {
                await transaction
                    .RollbackAsync();
            }
            catch
            {
            }


            return """
            {
                "success": false,
                "status": 500,
                "message": "Document transfer could not be saved"
            }
            """;
        }
    }


    // ==========================================
    // INBOX
    // ==========================================

    private async Task<string> GetInboxAsync(
        JsonElement data
    )
    {
        string sessionToken =
            GetStringProperty(
                data,
                "sessionToken"
            );


        var currentSession = await sessionStore.FindAsync(sessionToken);
        if (currentSession == null)
        {
            return """
            {
                "success": false,
                "status": 401,
                "message": "Invalid or expired session"
            }
            """;
        }


        await using var connection =
            new NpgsqlConnection(
                connectionString
            );

        await connection.OpenAsync();


        string sql = @"
            SELECT
                dt.id,
                sender.username,
                dt.original_file_name,
                dt.file_size,
                dt.status,
                dt.created_at
            FROM document_transfers dt
            INNER JOIN users sender
                ON sender.id = dt.sender_id
            WHERE dt.receiver_id = @receiverId
            ORDER BY dt.created_at DESC, dt.id DESC;
        ";


        await using var command =
            new NpgsqlCommand(
                sql,
                connection
            );


        command.Parameters.AddWithValue(
            "receiverId",
            currentSession.UserId
        );


        var documents =
            new List<object>();


        await using (
            var reader =
                await command
                    .ExecuteReaderAsync()
        )
        {
            while (await reader.ReadAsync())
            {
                documents.Add(
                    new
                    {
                        id =
                            reader.GetInt32(0),

                        senderUsername =
                            reader.GetString(1),

                        originalFileName =
                            reader.GetString(2),

                        fileSize =
                            reader.GetInt64(3),

                        status =
                            reader.GetString(4),

                        createdAt =
                            reader.GetDateTime(5)
                                .ToString(
                                    "yyyy-MM-dd HH:mm",
                                    CultureInfo.InvariantCulture
                                )
                    }
                );
            }
        }


        return JsonSerializer.Serialize(
            new
            {
                success = true,
                status = 200,
                message = "Inbox loaded successfully",
                documents = documents
            }
        );
    }


    // ==========================================
    // SENT DOCUMENTS
    // ==========================================

    private async Task<string> GetSentAsync(
        JsonElement data
    )
    {
        string sessionToken =
            GetStringProperty(
                data,
                "sessionToken"
            );


        var currentSession = await sessionStore.FindAsync(sessionToken);
        if (currentSession == null)
        {
            return """
            {
                "success": false,
                "status": 401,
                "message": "Invalid or expired session"
            }
            """;
        }


        await using var connection =
            new NpgsqlConnection(
                connectionString
            );

        await connection.OpenAsync();


        string sql = @"
            SELECT
                dt.id,
                receiver.username,
                dt.original_file_name,
                dt.file_size,
                dt.status,
                dt.created_at
            FROM document_transfers dt
            INNER JOIN users receiver
                ON receiver.id = dt.receiver_id
            WHERE dt.sender_id = @senderId
            ORDER BY dt.created_at DESC, dt.id DESC;
        ";


        await using var command =
            new NpgsqlCommand(
                sql,
                connection
            );


        command.Parameters.AddWithValue(
            "senderId",
            currentSession.UserId
        );


        var documents =
            new List<object>();


        await using (
            var reader =
                await command
                    .ExecuteReaderAsync()
        )
        {
            while (await reader.ReadAsync())
            {
                documents.Add(
                    new
                    {
                        id =
                            reader.GetInt32(0),

                        receiverUsername =
                            reader.GetString(1),

                        originalFileName =
                            reader.GetString(2),

                        fileSize =
                            reader.GetInt64(3),

                        status =
                            reader.GetString(4),

                        createdAt =
                            reader.GetDateTime(5)
                                .ToString(
                                    "yyyy-MM-dd HH:mm",
                                    CultureInfo.InvariantCulture
                                )
                    }
                );
            }
        }


        return JsonSerializer.Serialize(
            new
            {
                success = true,
                status = 200,
                message = "Sent documents loaded successfully",
                documents = documents
            }
        );
    }


    // ==========================================
    // DOWNLOAD DOCUMENT INFO
    // ==========================================

    public async Task<DocumentDownloadResult>
        GetDocumentDownloadAsync(
            string sessionToken,
            int transferId
        )
    {
        var currentSession = await sessionStore.FindAsync(sessionToken);
        if (currentSession == null)
        {
            return new DocumentDownloadResult
            {
                Success = false,
                Status = 401,
                Message = "Invalid or expired session"
            };
        }


        if (transferId <= 0)
        {
            return new DocumentDownloadResult
            {
                Success = false,
                Status = 400,
                Message = "Invalid transfer id"
            };
        }


        await using var connection =
            new NpgsqlConnection(
                connectionString
            );

        await connection.OpenAsync();


        string sql = @"
            SELECT
                original_file_name,
                stored_file_name,
                file_size,
                document_hash,
                encrypted_aes_key,
                aes_nonce,
                aes_tag
            FROM document_transfers
            WHERE id = @transferId
              AND receiver_id = @receiverId;
        ";


        await using var command =
            new NpgsqlCommand(
                sql,
                connection
            );


        command.Parameters.AddWithValue(
            "transferId",
            transferId
        );

        command.Parameters.AddWithValue(
            "receiverId",
            currentSession.UserId
        );


        await using var reader =
            await command
                .ExecuteReaderAsync();


        if (!await reader.ReadAsync())
        {
            return new DocumentDownloadResult
            {
                Success = false,
                Status = 404,
                Message = "Document not found"
            };
        }


        string protectedAesKey =
            reader.GetString(4);


        string aesKey;

        try
        {
            aesKey =
                keyProtector.UnprotectKey(
                    protectedAesKey
                );
        }
        catch
        {
            return new DocumentDownloadResult
            {
                Success = false,
                Status = 500,
                Message = "Document key could not be opened"
            };
        }


        return new DocumentDownloadResult
        {
            Success = true,
            Status = 200,
            Message = "Document ready",
            TransferId = transferId,
            OriginalFileName =
                reader.GetString(0),
            StoredFileName =
                reader.GetString(1),
            FileSize =
                reader.GetInt64(2),
            DocumentHash =
                reader.GetString(3),
            AesKey =
                aesKey,
            AesNonce =
                reader.GetString(5),
            AesTag =
                reader.GetString(6)
        };
    }


    // ==========================================
    // MARK DOWNLOADED
    // ==========================================

    public async Task MarkDocumentDownloadedAsync(
        string sessionToken,
        int transferId
    )
    {
        var currentSession = await sessionStore.FindAsync(sessionToken);
        if (currentSession == null)
        {
            return;
        }


        await using var connection =
            new NpgsqlConnection(
                connectionString
            );

        await connection.OpenAsync();


        string sql = @"
            UPDATE document_transfers
            SET status = 'Downloaded'
            WHERE id = @transferId
              AND receiver_id = @receiverId
              AND status = 'Sent';
        ";


        await using var command =
            new NpgsqlCommand(
                sql,
                connection
            );


        command.Parameters.AddWithValue(
            "transferId",
            transferId
        );

        command.Parameters.AddWithValue(
            "receiverId",
            currentSession.UserId
        );


        await command
            .ExecuteNonQueryAsync();
    }


    // ==========================================
    // MARK VERIFIED
    // ==========================================

    private async Task<string> MarkVerifiedAsync(
        JsonElement data
    )
    {
        string sessionToken =
            GetStringProperty(
                data,
                "sessionToken"
            );


        int transferId =
            GetInt32Property(
                data,
                "transferId"
            );


        var currentSession = await sessionStore.FindAsync(sessionToken);
        if (currentSession == null)
        {
            return """
            {
                "success": false,
                "status": 401,
                "message": "Invalid or expired session"
            }
            """;
        }


        if (transferId <= 0)
        {
            return """
            {
                "success": false,
                "status": 400,
                "message": "Invalid transfer id"
            }
            """;
        }


        await using var connection =
            new NpgsqlConnection(
                connectionString
            );

        await connection.OpenAsync();


        // Serialize status checks and the VERIFIED append for this transfer.
        await using var transaction = await connection.BeginTransactionAsync();
        if (!await SessionStore.LockValidAsync(connection, transaction, sessionToken))
            return """{"success":false,"status":401}""";
        string selectSql = @"
            SELECT status, document_hash
            FROM document_transfers
            WHERE id = @transferId
              AND receiver_id = @receiverId
            FOR UPDATE;
        ";


        string currentStatus;
        string documentHash;


        await using (
            var selectCommand =
                new NpgsqlCommand(
                    selectSql,
                    connection,
                    transaction
                )
        )
        {
            selectCommand.Parameters.AddWithValue(
                "transferId",
                transferId
            );

            selectCommand.Parameters.AddWithValue(
                "receiverId",
                currentSession.UserId
            );


            await using var reader =
                await selectCommand
                    .ExecuteReaderAsync();


            if (!await reader.ReadAsync())
            {
                return """
                {
                    "success": false,
                    "status": 404,
                    "message": "Document not found"
                }
                """;
            }


            currentStatus =
                reader.GetString(0);

            documentHash =
                reader.GetString(1);
        }


        if (string.Equals(
                currentStatus,
                "Verified",
                StringComparison.OrdinalIgnoreCase
            ))
        {
            return """
            {
                "success": true,
                "status": 200,
                "message": "Document already verified"
            }
            """;
        }


        try
        {
            string updateSql = @"
                UPDATE document_transfers
                SET status = 'Verified'
                WHERE id = @transferId
                  AND receiver_id = @receiverId;
            ";


            await using var updateCommand =
                new NpgsqlCommand(
                    updateSql,
                    connection,
                    transaction
                );


            updateCommand.Parameters.AddWithValue(
                "transferId",
                transferId
            );

            updateCommand.Parameters.AddWithValue(
                "receiverId",
                currentSession.UserId
            );


            await updateCommand
                .ExecuteNonQueryAsync();


            await AddBlockchainBlockAsync(
                connection,
                transaction,
                transferId,
                documentHash,
                "VERIFIED"
            );


            await transaction
                .CommitAsync();


            return """
            {
                "success": true,
                "status": 200,
                "message": "Document verified"
            }
            """;
        }

        catch
        {
            try
            {
                await transaction
                    .RollbackAsync();
            }
            catch
            {
            }


            return """
            {
                "success": false,
                "status": 500,
                "message": "Verification could not be saved"
            }
            """;
        }
    }


    // ==========================================
    // BLOCKCHAIN HISTORY
    // ==========================================

    private async Task<string> GetHistoryAsync(
        JsonElement data
    )
    {
        string sessionToken =
            GetStringProperty(
                data,
                "sessionToken"
            );


        var currentSession = await sessionStore.FindAsync(sessionToken);
        if (currentSession == null)
        {
            return """
            {
                "success": false,
                "status": 401,
                "message": "Invalid or expired session"
            }
            """;
        }


        await using var connection =
            new NpgsqlConnection(
                connectionString
            );

        await connection.OpenAsync();


        string sql = @"
            SELECT
                bb.id,
                bb.transfer_id,
                dt.original_file_name,
                bb.action,
                bb.created_at,
                bb.previous_hash,
                bb.block_hash
            FROM blockchain_blocks bb
            INNER JOIN document_transfers dt
                ON dt.id = bb.transfer_id
            WHERE
                dt.sender_id = @currentUserId
                OR
                dt.receiver_id = @currentUserId
            ORDER BY bb.id ASC;
        ";


        var blocks =
            new List<object>();


        await using (
            var command =
                new NpgsqlCommand(
                    sql,
                    connection
                )
        )
        {
            command.Parameters.AddWithValue(
                "currentUserId",
                currentSession.UserId
            );


            await using var reader =
                await command
                    .ExecuteReaderAsync();


            while (await reader.ReadAsync())
            {
                blocks.Add(
                    new
                    {
                        id =
                            reader.GetInt32(0),

                        transferId =
                            reader.GetInt32(1),

                        originalFileName =
                            reader.GetString(2),

                        action =
                            reader.GetString(3),

                        createdAt =
                            reader.GetDateTime(4)
                                .ToString(
                                    "yyyy-MM-dd HH:mm:ss",
                                    CultureInfo.InvariantCulture
                                ),

                        previousHash =
                            reader.IsDBNull(5)
                                ? ""
                                : reader.GetString(5),

                        blockHash =
                            reader.GetString(6)
                    }
                );
            }
        }


        bool chainValid =
            await ValidateBlockchainAsync(
                connection
            );


        return JsonSerializer.Serialize(
            new
            {
                success = true,
                status = 200,
                message = "Blockchain history loaded",
                chainValid = chainValid,
                blocks = blocks
            }
        );
    }




    // ==========================================
    // BLOCKCHAIN CORE
    // ==========================================

    private static async Task AddBlockchainBlockAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        int transferId,
        string documentHash,
        string action
    )
    {
        // Server сейчас обрабатывает клиентов
        // последовательно, но lock делает цепочку
        // корректной даже если позже добавим
        // параллельность.
        await using (
            var lockCommand =
                new NpgsqlCommand(
                    "LOCK TABLE blockchain_blocks IN EXCLUSIVE MODE;",
                    connection,
                    transaction
                )
        )
        {
            await lockCommand
                .ExecuteNonQueryAsync();
        }


        string previousHash =
            new string(
                '0',
                64
            );


        const string lastBlockSql = @"
            SELECT block_hash
            FROM blockchain_blocks
            ORDER BY id DESC
            LIMIT 1;
        ";


        await using (
            var previousCommand =
                new NpgsqlCommand(
                    lastBlockSql,
                    connection,
                    transaction
                )
        )
        {
            object? previousResult =
                await previousCommand
                    .ExecuteScalarAsync();


            if (previousResult is string savedHash &&
                !string.IsNullOrWhiteSpace(
                    savedHash
                ))
            {
                previousHash =
                    savedHash;
            }
        }


        // TIMESTAMP в PostgreSQL у нас без timezone.
        // Округляем до миллисекунд, чтобы одно и то же
        // время одинаково участвовало в Hash при проверке.
        long ticks =
            DateTime.UtcNow.Ticks;

        ticks -=
            ticks %
            TimeSpan.TicksPerMillisecond;


        DateTime createdAt =
            new DateTime(
                ticks,
                DateTimeKind.Unspecified
            );


        string blockHash =
            CalculateBlockHash(
                transferId,
                documentHash,
                action,
                createdAt,
                previousHash
            );


        string insertSql = @"
            INSERT INTO blockchain_blocks
            (
                transfer_id,
                document_hash,
                action,
                previous_hash,
                block_hash,
                created_at
            )
            VALUES
            (
                @transferId,
                @documentHash,
                @action,
                @previousHash,
                @blockHash,
                @createdAt
            );
        ";


        await using var insertCommand =
            new NpgsqlCommand(
                insertSql,
                connection,
                transaction
            );


        insertCommand.Parameters.AddWithValue(
            "transferId",
            transferId
        );

        insertCommand.Parameters.AddWithValue(
            "documentHash",
            documentHash
        );

        insertCommand.Parameters.AddWithValue(
            "action",
            action
        );

        insertCommand.Parameters.AddWithValue(
            "previousHash",
            previousHash
        );

        insertCommand.Parameters.AddWithValue(
            "blockHash",
            blockHash
        );

        insertCommand.Parameters.AddWithValue(
            "createdAt",
            createdAt
        );


        await insertCommand
            .ExecuteNonQueryAsync();
    }


    private static string CalculateBlockHash(
        int transferId,
        string documentHash,
        string action,
        DateTime createdAt,
        string previousHash
    )
    {
        string timeText =
            createdAt.ToString(
                "yyyy-MM-ddTHH:mm:ss.fff",
                CultureInfo.InvariantCulture
            );


        string blockData =
            transferId
            + "|"
            + documentHash
            + "|"
            + action
            + "|"
            + timeText
            + "|"
            + previousHash;


        byte[] hashBytes =
            SHA256.HashData(
                Encoding.UTF8.GetBytes(
                    blockData
                )
            );


        return Convert.ToHexString(
            hashBytes
        );
    }


    private static async Task<bool>
        ValidateBlockchainAsync(
            NpgsqlConnection connection
        )
    {
        string expectedPreviousHash =
            new string(
                '0',
                64
            );


        const string sql = @"
            SELECT
                transfer_id,
                document_hash,
                action,
                created_at,
                previous_hash,
                block_hash
            FROM blockchain_blocks
            ORDER BY id ASC;
        ";


        await using var command =
            new NpgsqlCommand(
                sql,
                connection
            );


        await using var reader =
            await command
                .ExecuteReaderAsync();


        while (await reader.ReadAsync())
        {
            int transferId =
                reader.GetInt32(0);

            string documentHash =
                reader.GetString(1);

            string action =
                reader.GetString(2);

            DateTime createdAt =
                reader.GetDateTime(3);

            string previousHash =
                reader.IsDBNull(4)
                    ? ""
                    : reader.GetString(4);

            string savedBlockHash =
                reader.GetString(5);


            if (!string.Equals(
                    previousHash,
                    expectedPreviousHash,
                    StringComparison.Ordinal
                ))
            {
                return false;
            }


            string calculatedBlockHash =
                CalculateBlockHash(
                    transferId,
                    documentHash,
                    action,
                    createdAt,
                    previousHash
                );


            if (!string.Equals(
                    savedBlockHash,
                    calculatedBlockHash,
                    StringComparison.Ordinal
                ))
            {
                return false;
            }


            expectedPreviousHash =
                savedBlockHash;
        }


        return true;
    }


    // ==========================================
    // SMALL HELPERS
    // ==========================================

    private static string GetStringProperty(
        JsonElement data,
        string propertyName
    )
    {
        if (data.TryGetProperty(
                propertyName,
                out JsonElement property
            ))
        {
            return property.GetString() ?? "";
        }

        return "";
    }


    private static int GetInt32Property(
        JsonElement data,
        string propertyName
    )
    {
        if (data.TryGetProperty(
                propertyName,
                out JsonElement property
            ) &&
            property.TryGetInt32(
                out int value
            ))
        {
            return value;
        }


        return 0;
    }


    private static bool IsSha256Hex(
        string value
    )
    {
        if (value.Length != 64)
        {
            return false;
        }

        foreach (char character in value)
        {
            bool isDigit =
                character >= '0' &&
                character <= '9';

            bool isLowerHex =
                character >= 'a' &&
                character <= 'f';

            bool isUpperHex =
                character >= 'A' &&
                character <= 'F';

            if (!isDigit &&
                !isLowerHex &&
                !isUpperHex)
            {
                return false;
            }
        }

        return true;
    }


    // ==========================================
    // PASSWORD RESET DATA
    // ==========================================

    private class PasswordResetData
    {
        public string Code { get; set; } = "";

        public DateTimeOffset ExpiresAt { get; set; }
    }
}

public class DocumentDownloadResult
{
    public bool Success { get; set; }

    public int Status { get; set; }

    public string Message { get; set; } = "";

    public int TransferId { get; set; }

    public string OriginalFileName { get; set; } = "";

    public string StoredFileName { get; set; } = "";

    public long FileSize { get; set; }

    public string DocumentHash { get; set; } = "";

    public string AesKey { get; set; } = "";

    public string AesNonce { get; set; } = "";

    public string AesTag { get; set; } = "";
}
