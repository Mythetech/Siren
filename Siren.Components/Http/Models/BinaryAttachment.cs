using LiteDB;

namespace Siren.Components.Http.Models
{
    public class BinaryAttachment
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public string FileName { get; set; } = "";

        public string ContentType { get; set; } = "application/octet-stream";

        [BsonIgnore]
        public byte[]? Data { get; set; }

        public string? DataBase64 { get; set; }

        public long Size { get; set; }

        /// <summary>
        /// The file's contents. Only the text form is saved, so that is read when the bytes are gone.
        /// </summary>
        /// <exception cref="AttachmentUnavailableException">Neither form is there.</exception>
        public byte[] GetContents()
        {
            if (Data is not null)
                return Data;

            // An empty file has no text to save either
            if (string.IsNullOrEmpty(DataBase64))
                return Size == 0 ? [] : throw new AttachmentUnavailableException(FileName);

            try
            {
                return Convert.FromBase64String(DataBase64);
            }
            catch (FormatException)
            {
                throw new AttachmentUnavailableException(FileName);
            }
        }

        public BinaryAttachment Copy()
        {
            return new BinaryAttachment
            {
                Id = Guid.NewGuid(),
                FileName = FileName,
                ContentType = ContentType,
                Data = Data?.ToArray(),
                DataBase64 = DataBase64,
                Size = Size
            };
        }
    }
}

