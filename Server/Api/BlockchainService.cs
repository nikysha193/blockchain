using System.Globalization;
using System.Text;
using System.Security.Cryptography;
using System.Text.Json;
using Npgsql;
using Server.Auth;
using Server.Security;

namespace Server.Api;

internal static class BlockchainService
{
    public static async Task<string> HistoryAsync(string connectionString, int userId)
    {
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
                userId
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

    internal static async Task AddBlockchainBlockAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        int transferId,
        string documentHash,
        string action
    )
    {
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

}
