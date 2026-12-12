namespace VetClinic.Web.Services;

/// <summary>
/// Optional pet photo. One file per pet is kept outside wwwroot (App_Data/pet-photos/{petId}.jpg|png|webp),
/// so photos are never public: PetsController.Photo serves a photo only to users who may see the pet.
/// The file type is decided from the file's first bytes, not from its name or the browser's content type,
/// so only real JPEG, PNG and WebP images are stored.
/// </summary>
public class PetPhotoStore(string directory)
{
    public const long MaxBytes = 2 * 1024 * 1024;

    /// <summary>For the file input's accept attribute.</summary>
    public const string AcceptedTypes = "image/jpeg,image/png,image/webp";

    private static readonly PhotoFormat[] Formats =
    [
        new("jpg", "image/jpeg"),
        new("png", "image/png"),
        new("webp", "image/webp")
    ];

    /// <summary>Reads and checks an upload. Nothing is stored yet.</summary>
    public static async Task<PhotoUpload> ReadAsync(IFormFile file)
    {
        if (file.Length == 0)
            return PhotoUpload.Fail("Seçilen dosya boş.");
        if (file.Length > MaxBytes)
            return PhotoUpload.Fail("Fotoğraf en fazla 2 MB olabilir.");

        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer);
        var bytes = buffer.ToArray();
        var format = Detect(bytes);
        return format == null
            ? PhotoUpload.Fail("Yalnızca JPEG, PNG veya WebP biçiminde fotoğraf yüklenebilir.")
            : new PhotoUpload(bytes, format, null);
    }

    /// <summary>Stores the photo of the pet; an earlier photo (in any format) is replaced.</summary>
    public async Task SaveAsync(int petId, PhotoUpload upload)
    {
        if (upload.Bytes == null || upload.Format == null)
            throw new ArgumentException("The upload was not valid.", nameof(upload));

        Directory.CreateDirectory(directory);
        Delete(petId);
        await File.WriteAllBytesAsync(PathOf(petId, upload.Format), upload.Bytes);
    }

    /// <summary>The stored photo of the pet, or null when it has none.</summary>
    public StoredPhoto? Find(int petId)
    {
        foreach (var format in Formats)
        {
            var path = PathOf(petId, format);
            if (File.Exists(path))
                return new StoredPhoto(path, format.ContentType);
        }
        return null;
    }

    public bool Exists(int petId) => Find(petId) != null;

    public void Delete(int petId)
    {
        foreach (var format in Formats)
            File.Delete(PathOf(petId, format)); // no error when the file does not exist
    }

    private string PathOf(int petId, PhotoFormat format) => Path.Combine(directory, $"{petId}.{format.Extension}");

    private static PhotoFormat? Detect(byte[] b)
    {
        if (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF)
            return Formats[0];
        if (b.Length >= 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47
            && b[4] == 0x0D && b[5] == 0x0A && b[6] == 0x1A && b[7] == 0x0A)
            return Formats[1];
        if (b.Length >= 12 && b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F'
            && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P')
            return Formats[2];
        return null;
    }
}

public record PhotoFormat(string Extension, string ContentType);

public record PhotoUpload(byte[]? Bytes, PhotoFormat? Format, string? Error)
{
    public static PhotoUpload Fail(string error) => new(null, null, error);
}

public record StoredPhoto(string Path, string ContentType);
