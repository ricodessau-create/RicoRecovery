using System.Text;
using RicoRecovery.Core.Models;

namespace RicoRecovery.Recovery.Carving;

public static class SignatureCatalog
{
    private const long MiB = 1024L * 1024;
    private const long GiB = 1024L * MiB;

    public static IReadOnlyList<FileSignature> All { get; } = Build();

    private static List<FileSignature> Build() =>
    [
        Make("JPEG", "jpg", FileCategory.Image, [0xFF, 0xD8, 0xFF], ExtentStrategy.Jpeg, 128, 256 * MiB),
        Make("PNG", "png", FileCategory.Image, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], ExtentStrategy.Png, 64, 256 * MiB),
        Make("GIF87a", "gif", FileCategory.Image, Ascii("GIF87a"), ExtentStrategy.Gif, 20, 64 * MiB),
        Make("GIF89a", "gif", FileCategory.Image, Ascii("GIF89a"), ExtentStrategy.Gif, 20, 64 * MiB),
        Make("BMP", "bmp", FileCategory.Image, Ascii("BM"), ExtentStrategy.Bmp, 58, 256 * MiB),
        Make("TIFF (Intel)", "tif", FileCategory.Image, [0x49, 0x49, 0x2A, 0x00], ExtentStrategy.Unbounded, 1024, 256 * MiB),
        Make("TIFF (Motorola)", "tif", FileCategory.Image, [0x4D, 0x4D, 0x00, 0x2A], ExtentStrategy.Unbounded, 1024, 256 * MiB),
        Make("Canon RAW (CR2)", "cr2", FileCategory.Image, [0x49, 0x49, 0x2A, 0x00, 0x10, 0x00, 0x00, 0x00, 0x43, 0x52], ExtentStrategy.Unbounded, 4096, 128 * MiB),
        Make("Fujifilm RAW (RAF)", "raf", FileCategory.Image, Ascii("FUJIFILMCCD-RAW "), ExtentStrategy.Unbounded, 4096, 128 * MiB),
        Make("MP4 / MOV", "mp4", FileCategory.Video, Ascii("ftyp"), ExtentStrategy.Mp4, 32, 16 * GiB, 4),
        Make("RIFF (WAV / AVI)", "wav", FileCategory.Audio, Ascii("RIFF"), ExtentStrategy.Riff, 44, 4 * GiB),
        Make("Matroska / WebM", "mkv", FileCategory.Video, [0x1A, 0x45, 0xDF, 0xA3], ExtentStrategy.Matroska, 256, 16 * GiB),
        Make("MPEG-Programmstrom", "mpg", FileCategory.Video, [0x00, 0x00, 0x01, 0xBA], ExtentStrategy.MpegProgram, 2048, 4 * GiB),
        Make("MP3 (ID3)", "mp3", FileCategory.Audio, Ascii("ID3"), ExtentStrategy.Mp3, 1024, 512 * MiB),
        Make("MP3 (FFFB)", "mp3", FileCategory.Audio, [0xFF, 0xFB], ExtentStrategy.Mp3, 4096, 512 * MiB),
        Make("MP3 (FFFA)", "mp3", FileCategory.Audio, [0xFF, 0xFA], ExtentStrategy.Mp3, 4096, 512 * MiB),
        Make("MP3 (FFF3)", "mp3", FileCategory.Audio, [0xFF, 0xF3], ExtentStrategy.Mp3, 4096, 512 * MiB),
        Make("MP3 (FFF2)", "mp3", FileCategory.Audio, [0xFF, 0xF2], ExtentStrategy.Mp3, 4096, 512 * MiB),
        Make("AAC (ADTS, MPEG-4)", "aac", FileCategory.Audio, [0xFF, 0xF1], ExtentStrategy.Adts, 2048, 512 * MiB),
        Make("AAC (ADTS, MPEG-2)", "aac", FileCategory.Audio, [0xFF, 0xF9], ExtentStrategy.Adts, 2048, 512 * MiB),
        Make("FLAC", "flac", FileCategory.Audio, Ascii("fLaC"), ExtentStrategy.Unbounded, 4096, 1 * GiB),
        Make("Ogg", "ogg", FileCategory.Audio, Ascii("OggS"), ExtentStrategy.Ogg, 32, 1 * GiB),
        Make("OLE (DOC / XLS / PPT)", "ole", FileCategory.Document, [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1], ExtentStrategy.Ole, 1536, 2 * GiB),
        Make("ZIP (ZIP / DOCX / XLSX / PPTX / APK)", "zip", FileCategory.Archive, [0x50, 0x4B, 0x03, 0x04], ExtentStrategy.Zip, 98, 4 * GiB),
        Make("PDF", "pdf", FileCategory.Document, Ascii("%PDF-"), ExtentStrategy.Pdf, 64, 1 * GiB),
        Make("RTF", "rtf", FileCategory.Document, Ascii("{\\rtf1"), ExtentStrategy.Rtf, 32, 64 * MiB),
        Make("Text (UTF-8 mit BOM)", "txt", FileCategory.Document, [0xEF, 0xBB, 0xBF], ExtentStrategy.Text, 128, 8 * MiB),
        Make("RAR 4", "rar", FileCategory.Archive, [0x52, 0x61, 0x72, 0x21, 0x1A, 0x07, 0x00], ExtentStrategy.Rar, 20, 16 * GiB),
        Make("RAR 5", "rar", FileCategory.Archive, [0x52, 0x61, 0x72, 0x21, 0x1A, 0x07, 0x01, 0x00], ExtentStrategy.Rar, 20, 16 * GiB),
        Make("7-Zip", "7z", FileCategory.Archive, [0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C], ExtentStrategy.SevenZip, 32, 16 * GiB),
        Make("TAR", "tar", FileCategory.Archive, Ascii("ustar"), ExtentStrategy.Tar, 1024, 16 * GiB, 257),
        Make("SQLite", "sqlite", FileCategory.Database, Ascii("SQLite format 3\0"), ExtentStrategy.Sqlite, 512, 16 * GiB),
        Make("Adobe Photoshop", "psd", FileCategory.Image, Ascii("8BPS"), ExtentStrategy.Unbounded, 26, 2 * GiB),
        Make("Windows Icon", "ico", FileCategory.Image, [0x00, 0x00, 0x01, 0x00], ExtentStrategy.Unbounded, 22, 64 * MiB),
        Make("Windows Cursor", "cur", FileCategory.Image, [0x00, 0x00, 0x02, 0x00], ExtentStrategy.Unbounded, 22, 64 * MiB),
        Make("JPEG 2000", "jp2", FileCategory.Image, [0x00, 0x00, 0x00, 0x0C, 0x6A, 0x50, 0x20, 0x20], ExtentStrategy.Unbounded, 32, 2 * GiB),
        Make("GZIP", "gz", FileCategory.Archive, [0x1F, 0x8B, 0x08], ExtentStrategy.Unbounded, 18, 16 * GiB),
        Make("BZIP2", "bz2", FileCategory.Archive, Ascii("BZh"), ExtentStrategy.Unbounded, 14, 16 * GiB),
        Make("XZ", "xz", FileCategory.Archive, [0xFD, 0x37, 0x7A, 0x58, 0x5A, 0x00], ExtentStrategy.Unbounded, 32, 16 * GiB),
        Make("Zstandard", "zst", FileCategory.Archive, [0x28, 0xB5, 0x2F, 0xFD], ExtentStrategy.Unbounded, 9, 16 * GiB),
        Make("LZ4 Frame", "lz4", FileCategory.Archive, [0x04, 0x22, 0x4D, 0x18], ExtentStrategy.Unbounded, 15, 16 * GiB),
        Make("Microsoft Cabinet", "cab", FileCategory.Archive, Ascii("MSCF"), ExtentStrategy.Unbounded, 36, 4 * GiB),
        Make("Windows Imaging (WIM)", "wim", FileCategory.Archive, Ascii("MSWIM\0\0\0"), ExtentStrategy.Unbounded, 208, 16 * GiB),
        Make("ISO 9660", "iso", FileCategory.Archive, Ascii("CD001"), ExtentStrategy.Unbounded, 17 * 2048L, 64 * GiB, 1 * 2048 + 1),
        Make("DICOM", "dcm", FileCategory.Other, Ascii("DICM"), ExtentStrategy.Unbounded, 132, 4 * GiB, 128),
        Make("Windows Registry Hive", "dat", FileCategory.Other, Ascii("regf"), ExtentStrategy.Unbounded, 4096, 2 * GiB),
        Make("Outlook PST / OST", "pst", FileCategory.Other, Ascii("!BDN"), ExtentStrategy.Unbounded, 512, 64 * GiB),
        Make("Virtual Hard Disk (VHD)", "vhd", FileCategory.Other, Ascii("conectix"), ExtentStrategy.Unbounded, 512, 64 * GiB),
        Make("Virtual Hard Disk (VHDX)", "vhdx", FileCategory.Other, Ascii("vhdxfile"), ExtentStrategy.Unbounded, 64 * 1024, 64 * GiB),
        Make("SQLite Journal", "journal", FileCategory.Database, [0xD9, 0xD5, 0x05, 0xF9, 0x20, 0xA1, 0x63, 0xD7], ExtentStrategy.Unbounded, 28, 4 * GiB),
        Make("Java Class", "class", FileCategory.Other, [0xCA, 0xFE, 0xBA, 0xBE], ExtentStrategy.Unbounded, 10, 64 * MiB),
        Make("ELF Executable", "elf", FileCategory.Other, [0x7F, 0x45, 0x4C, 0x46], ExtentStrategy.Unbounded, 52, 4 * GiB),
        Make("Mach-O 64-bit", "macho", FileCategory.Other, [0xCF, 0xFA, 0xED, 0xFE], ExtentStrategy.Unbounded, 32, 4 * GiB),
        Make("Mach-O 32-bit", "macho", FileCategory.Other, [0xCE, 0xFA, 0xED, 0xFE], ExtentStrategy.Unbounded, 28, 4 * GiB),
        Make("Apple Property List (Binary)", "plist", FileCategory.Other, Ascii("bplist00"), ExtentStrategy.Unbounded, 40, 64 * MiB),
        Make("Windows Event Log", "evtx", FileCategory.Other, Ascii("ElfFile\0"), ExtentStrategy.Unbounded, 4096, 4 * GiB),
        Make("Windows Thumbnail Cache", "db", FileCategory.Database, Ascii("CMMM"), ExtentStrategy.Unbounded, 32, 2 * GiB)
    ];

    private static FileSignature Make(
        string name,
        string extension,
        FileCategory category,
        byte[] header,
        ExtentStrategy strategy,
        long minSize,
        long maxSize,
        int headerOffset = 0) =>
        new(name, extension, category, headerOffset, header, strategy, minSize, maxSize);

    private static byte[] Ascii(string text) => Encoding.ASCII.GetBytes(text);
}
