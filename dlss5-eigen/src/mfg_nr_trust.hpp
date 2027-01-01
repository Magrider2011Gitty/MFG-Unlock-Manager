// Nur NVIDIAs unveränderte Datei: Unterschrift gültig und vom Unternehmen „NVIDIA Corporation“
#pragma once
#include <windows.h>
#include <wincrypt.h>
#include <softpub.h>
#include <wintrust.h>
#include <string>
#pragma comment(lib, "wintrust.lib")
#pragma comment(lib, "crypt32.lib")

namespace mfg_nr
{
	// Wer hat die Datei unterschrieben? Leer, wenn die Unterschrift fehlt oder die Datei danach verändert wurde.
	inline std::wstring signer(const wchar_t *file)
	{
		WINTRUST_FILE_INFO fi = { sizeof(fi) }; fi.pcwszFilePath = file;
		WINTRUST_DATA wd = { sizeof(wd) };
		wd.dwUIChoice = WTD_UI_NONE; wd.fdwRevocationChecks = WTD_REVOKE_NONE; wd.dwUnionChoice = WTD_CHOICE_FILE; wd.pFile = &fi;
		wd.dwStateAction = WTD_STATEACTION_VERIFY; wd.dwProvFlags = WTD_CACHE_ONLY_URL_RETRIEVAL;   // kein Netzzugriff im Spiel
		GUID action = WINTRUST_ACTION_GENERIC_VERIFY_V2;
		std::wstring who;
		if (WinVerifyTrust(static_cast<HWND>(INVALID_HANDLE_VALUE), &action, &wd) == ERROR_SUCCESS)
		{
			CRYPT_PROVIDER_DATA *pd = WTHelperProvDataFromStateData(wd.hWVTStateData);
			CRYPT_PROVIDER_SGNR *sg = pd != nullptr ? WTHelperGetProvSignerFromChain(pd, 0, FALSE, 0) : nullptr;
			CRYPT_PROVIDER_CERT *ct = sg != nullptr ? WTHelperGetProvCertFromChain(sg, 0) : nullptr;
			if (ct != nullptr && ct->pCert != nullptr)
			{
				wchar_t n[256] = {};
				if (CertGetNameStringW(ct->pCert, CERT_NAME_ATTR_TYPE, 0, const_cast<char *>(szOID_ORGANIZATION_NAME), n, 256) > 1) who = n;
			}
		}
		wd.dwStateAction = WTD_STATEACTION_CLOSE;
		WinVerifyTrust(static_cast<HWND>(INVALID_HANDLE_VALUE), &action, &wd);
		return who;
	}
	inline bool genuine(const wchar_t *file) { return signer(file) == L"NVIDIA Corporation"; }
}
