import hashlib
import json
import tempfile
import unittest
from pathlib import Path
from zipfile import ZipFile
from verify_distribution import verify_archive

class DistributionChecks(unittest.TestCase):
    def test_contract_and_tamper(self):
        with tempfile.TemporaryDirectory() as d:
            for full in (False, True):
                path=Path(d)/("ArabicGames-Windows-0.5.48-"+("Full-Install.zip" if full else "Update.zip"))
                prefix="ArabicGames-Windows/" if full else "files/"
                manifest="manifest.json" if full else "patch.json"
                entry="Install.ps1" if full else "Reading-Fix.ps1"
                payload=b"test fixture only"
                def write(*, version="0.5.48", data=payload, extra=None):
                    with ZipFile(path,"w") as out:
                        out.writestr(entry, "# test fixture")
                        out.writestr(manifest, json.dumps({"version":version,"files":[{"path":"GameTranslator.exe","sha256":hashlib.sha256(payload).hexdigest()}]}))
                        out.writestr(prefix+"GameTranslator.exe", data)
                        if extra: out.writestr(extra,"bad")
                write(); verify_archive(path,"0.5.48",full=full)
                for args in ({"version":"0.5.47"},{"data":b"tampered"},{"extra":prefix+"extra.dll"},{"extra":"../escape"},{"extra":prefix+"gametranslator.exe"}):
                    write(**args)
                    with self.assertRaises(ValueError): verify_archive(path,"0.5.48",full=full)
if __name__=="__main__":
    unittest.main()
