namespace ClientCSharp.Network;

internal sealed class BasicResponse
{
    public bool Success { get; set; }

    public string Message { get; set; } = "";
}

internal sealed class BlockItem
{
    public int Id { get; set; }

    public int TransferId { get; set; }

    public string OriginalFileName { get; set; } = "";

    public string Action { get; set; } = "";

    public string CreatedAt { get; set; } = "";

    public string PreviousHash { get; set; } = "";

    public string BlockHash { get; set; } = "";
}

internal sealed class DownloadResponse
{
    public bool Success { get; set; }

    public string Message { get; set; } = "";

    public int TransferId { get; set; }

    public string OriginalFileName { get; set; } = "";

    public long FileSize { get; set; }

    public string DocumentHash { get; set; } = "";

    public string AesKey { get; set; } = "";

    public string AesNonce { get; set; } = "";

    public string AesTag { get; set; } = "";
}

internal sealed class HistoryResponse
{
    public bool Success { get; set; }

    public string Message { get; set; } = "";

    public bool ChainValid { get; set; }

    public List<BlockItem>? Blocks { get; set; }
}

internal sealed class InboxDocument
{
    public string AnalysisStatus { get; set; } = "";
    public string DocumentType { get; set; } = "";
    public string Sensitivity { get; set; } = "";
    public string[] Categories { get; set; } = [];
    public int Id { get; set; }

    public string SenderUsername { get; set; } = "";

    public string OriginalFileName { get; set; } = "";

    public long FileSize { get; set; }

    public string Status { get; set; } = "";

    public string CreatedAt { get; set; } = "";

    public bool Working { get; set; }

    public string LocalVerification { get; set; } = "";

    public string DownloadUrl { get; set; } = "";
}

internal sealed class InboxResponse
{
    public bool Success { get; set; }

    public string Message { get; set; } = "";

    public List<InboxDocument>? Documents { get; set; }
}

internal sealed class SendResponse
{
    public bool Success { get; set; }

    public int Status { get; set; }

    public string Message { get; set; } = "";

    public int TransferId { get; set; }
}

internal sealed class SentDocument
{
    public string AnalysisStatus { get; set; } = "";
    public string DocumentType { get; set; } = "";
    public string Sensitivity { get; set; } = "";
    public string[] Categories { get; set; } = [];
    public int Id { get; set; }

    public string ReceiverUsername { get; set; } = "";

    public string OriginalFileName { get; set; } = "";

    public long FileSize { get; set; }

    public string Status { get; set; } = "";

    public string CreatedAt { get; set; } = "";
}

internal sealed class SentResponse
{
    public bool Success { get; set; }

    public string Message { get; set; } = "";

    public List<SentDocument>? Documents { get; set; }
}

internal sealed class SocketResponse
{
    public bool Success { get; set; }

    public int Status { get; set; }

    public string Message { get; set; } = "";

    public string Username { get; set; } = "";
    public int UserId { get; set; }
    public DateTimeOffset Expires { get; set; }
    public string SessionToken { get; set; } = "";
}

internal sealed class UserItem
{
    public int Id { get; set; }

    public string Username { get; set; } = "";
}

internal sealed class UsersResponse
{
    public bool Success { get; set; }

    public int Status { get; set; }

    public string Message { get; set; } = "";

    public List<UserItem>? Users { get; set; }
}
