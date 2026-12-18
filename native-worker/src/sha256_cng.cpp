#include "sha256_cng.hpp"

#include <windows.h>
#include <bcrypt.h>

#include <algorithm>
#include <cctype>
#include <cstdio>
#include <fstream>

namespace mcs {

bool ReadFileBytes(const std::filesystem::path& path, std::vector<uint8_t>& outBytes, std::string& outError) {
    std::ifstream ifs(path, std::ios::binary | std::ios::ate);
    if (!ifs.is_open()) {
        outError = "Cannot open file for reading.";
        return false;
    }
    const auto sz = ifs.tellg();
    if (sz <= 0) {
        outError = "File is empty or unreadable.";
        return false;
    }
    outBytes.resize(static_cast<size_t>(sz));
    ifs.seekg(0, std::ios::beg);
    if (!ifs.read(reinterpret_cast<char*>(outBytes.data()), sz)) {
        outError = "Failed to read file bytes into memory.";
        return false;
    }
    return true;
}

bool ComputeSha256Hex(const std::vector<uint8_t>& data, std::string& outHex, std::string& outError) {
    BCRYPT_ALG_HANDLE hAlg = nullptr;
    BCRYPT_HASH_HANDLE hHash = nullptr;
    NTSTATUS status = BCryptOpenAlgorithmProvider(&hAlg, BCRYPT_SHA256_ALGORITHM, nullptr, 0);
    if (status < 0) {
        outError = "BCryptOpenAlgorithmProvider(SHA256) failed.";
        return false;
    }

    DWORD hashObjLen = 0, cbData = 0;
    status = BCryptGetProperty(hAlg, BCRYPT_OBJECT_LENGTH, reinterpret_cast<PUCHAR>(&hashObjLen), sizeof(DWORD), &cbData, 0);
    if (status < 0) {
        BCryptCloseAlgorithmProvider(hAlg, 0);
        outError = "BCryptGetProperty(OBJECT_LENGTH) failed.";
        return false;
    }

    std::vector<uint8_t> hashObj(hashObjLen);
    status = BCryptCreateHash(hAlg, &hHash, hashObj.data(), hashObjLen, nullptr, 0, 0);
    if (status < 0) {
        BCryptCloseAlgorithmProvider(hAlg, 0);
        outError = "BCryptCreateHash failed.";
        return false;
    }

    if (!data.empty()) {
        status = BCryptHashData(hHash, const_cast<PUCHAR>(data.data()), static_cast<ULONG>(data.size()), 0);
        if (status < 0) {
            BCryptDestroyHash(hHash);
            BCryptCloseAlgorithmProvider(hAlg, 0);
            outError = "BCryptHashData failed.";
            return false;
        }
    }

    uint8_t digest[32] = {};
    status = BCryptFinishHash(hHash, digest, 32, 0);
    BCryptDestroyHash(hHash);
    BCryptCloseAlgorithmProvider(hAlg, 0);
    if (status < 0) {
        outError = "BCryptFinishHash failed.";
        return false;
    }

    char hexBuf[65] = {};
    for (int i = 0; i < 32; ++i) {
        std::snprintf(hexBuf + i * 2, 3, "%02x", digest[i]);
    }
    outHex.assign(hexBuf, 64);
    return true;
}

bool ReadExpectedSha256FromManifest(
    const std::filesystem::path& manifestPath,
    const std::string& modelFileName,
    std::string& outExpectedHex,
    std::string& outError) {
    std::vector<uint8_t> raw;
    if (!ReadFileBytes(manifestPath, raw, outError)) {
        return false;
    }
    std::string text(reinterpret_cast<const char*>(raw.data()), raw.size());

    const std::string keyToken = "\"" + modelFileName + "\"";
    auto keyPos = text.find(keyToken);
    if (keyPos == std::string::npos) {
        outError = "Model entry not found in manifest.json: " + modelFileName;
        return false;
    }

    auto shaKeyPos = text.find("\"sha256\"", keyPos);
    if (shaKeyPos == std::string::npos) {
        outError = "sha256 field missing in manifest.json for " + modelFileName;
        return false;
    }
    auto colonPos = text.find(':', shaKeyPos + 8);
    if (colonPos == std::string::npos) {
        outError = "Malformed manifest.json around sha256.";
        return false;
    }
    auto q1 = text.find('"', colonPos + 1);
    auto q2 = (q1 == std::string::npos) ? std::string::npos : text.find('"', q1 + 1);
    if (q1 == std::string::npos || q2 == std::string::npos || (q2 - q1 - 1) != 64) {
        outError = "Invalid 64-char hex sha256 value in manifest.json for " + modelFileName;
        return false;
    }

    outExpectedHex = text.substr(q1 + 1, 64);
    std::transform(outExpectedHex.begin(), outExpectedHex.end(), outExpectedHex.begin(),
                   [](unsigned char c) { return static_cast<char>(std::tolower(c)); });
    return true;
}

} // namespace mcs
