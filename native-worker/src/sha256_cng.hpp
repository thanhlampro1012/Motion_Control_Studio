#pragma once

#include <cstdint>
#include <filesystem>
#include <string>
#include <vector>

namespace mcs {

// Reads a file from a UTF-16 Windows path into memory (supports accented Vietnamese folders, zero TOCTOU).
bool ReadFileBytes(const std::filesystem::path& path, std::vector<uint8_t>& outBytes, std::string& outError);

// Computes lowercase hex SHA-256 using built-in Windows CNG (bcrypt.dll, zero third-party crypto deps).
bool ComputeSha256Hex(const std::vector<uint8_t>& data, std::string& outHex, std::string& outError);

// Extracts expected lowercase SHA-256 for a given model filename from manifest.json.
bool ReadExpectedSha256FromManifest(
    const std::filesystem::path& manifestPath,
    const std::string& modelFileName,
    std::string& outExpectedHex,
    std::string& outError);

} // namespace mcs
