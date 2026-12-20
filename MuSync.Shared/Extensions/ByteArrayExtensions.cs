using System.Buffers.Text;

namespace MuSync.Shared.Extensions;

public static class ByteArrayExtensions
{
    public static string ToBase64Url(this byte[] bytes) => Base64Url.EncodeToString(bytes);
}
