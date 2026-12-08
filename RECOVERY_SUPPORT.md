# Recovery support and limitations

This document describes what the current implementation can actually do. A signature match is not proof that a complete file can be reconstructed.

## Filesystem analysis

| Filesystem | Detection / metadata scan | Deleted-entry recovery | Notes |
|---|---|---|---|
| NTFS | Implemented | Metadata-dependent | Fragmented files depend on intact NTFS run metadata. |
| FAT16 | Implemented | Metadata-dependent | Deleted directory entries and FAT-chain state limit recovery. |
| FAT32 | Implemented | Metadata-dependent | Deleted directory entries and FAT-chain state limit recovery. |
| exFAT | Implemented | Metadata-dependent | Allocation bitmap and directory metadata affect reconstruction. |
| ext2 | Implemented | Metadata-dependent | Inode and block metadata must remain usable. |
| ext3 | Implemented | Metadata-dependent | Journal/reuse can remove or alter metadata. |
| ext4 | Implemented | Metadata-dependent | Extents and filesystem features affect what can be reconstructed. |
| ReFS, APFS, HFS+, XFS, Btrfs, UFS, ISO/UDF | Not implemented | Not supported | Do not treat a partition-type hint as filesystem support. |

## Signature carving

The catalog includes common image, video, audio, document, archive, database, and system-file signatures. Actual carving support is determined by the extent resolver:

| Reconstruction class | Current behavior |
|---|---|
| Format-aware extent resolution | JPEG, PNG, GIF, BMP, RIFF/WAV, MP4, Matroska, MPEG program stream, MP3, ADTS/AAC, Ogg, OLE, ZIP including ZIP64 end records, 7z, RAR, TAR, PDF, RTF, SQLite, UTF-8 text with BOM |
| Heuristic extent only | Formats registered with the generic unbounded strategy. The scanner estimates an end using the next known signature or a configured size limit and marks the result **Unverified**. This is not reliable reconstruction. |
| Fragmented-file reconstruction | Not generally available for signature-carved files. A header alone cannot reveal arbitrary fragment order. |
| Format-specific semantic validation | Available only where a format-specific resolver/validator exists. A recognized header alone does not mean the file opens correctly. |

Examples in the heuristic class include TIFF/RAW variants, PSD, ICO/CUR, JPEG 2000, GZIP/BZIP2/XZ/Zstandard/LZ4, CAB/WIM, ISO, DICOM, registry hives, PST/OST, VHDX, ELF/Mach-O, binary plist, EVTX and thumbnail databases. Their current status is **signature recognition plus heuristic boundary estimation**, not guaranteed complete recovery.

VHD is deliberately not listed as a start-of-file signature: its `conectix` cookie is a footer structure, so treating it as a file header would create false detections.

## Physical limits

No software can reconstruct bytes that have been overwritten, securely erased, discarded by SSD TRIM, or made inaccessible by encryption or physical damage. Signature carving is especially limited when files are fragmented. Recovery must always be written to a different physical device from the source. For irreplaceable data, create and verify a sector image first and avoid repeated scans of a failing drive.

## Release qualification

A passing CI build and unit-test suite verify code paths covered by those tests; they do not prove compatibility with every disk controller, filesystem variant, damaged medium, or real-world file. Before calling a release production-ready, test on disposable media and known-good test images, including fragmented files, damaged sectors, and restore-to-another-device workflows.
