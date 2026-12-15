"""공유된 펫 json 파일 형식을 확인해요. 사용법: python3 tools/validate_pets.py pets/a.json ..."""
import json
import os
import sys

BREEDS = {"cheese", "mackerel", "calico", "tuxedo", "black", "white", "siamese", "russian"}
OUTFITS = {
    "head": {"", "ribbon", "flower", "crown", "straw", "santa", "wizard", "frog"},
    "face": {"", "glasses", "shades"},
    "neck": {"", "bell", "bowtie", "scarf"},
}
LIMITS = {"id": 80, "name": 12, "owner": 39, "message": 40, "created": 10}

errors = []
for path in sys.argv[1:]:
    if not os.path.exists(path):
        continue  # 지운 파일
    if os.path.getsize(path) > 4096:
        errors.append(f"{path}: 파일이 너무 커요 (4KB 이하)")
        continue
    try:
        with open(path, encoding="utf-8") as f:
            pet = json.load(f)
    except Exception as e:  # noqa: BLE001
        errors.append(f"{path}: json을 읽을 수 없어요 ({e})")
        continue
    if not isinstance(pet, dict):
        errors.append(f"{path}: 객체여야 해요")
        continue
    for key, n in LIMITS.items():
        v = pet.get(key, "")
        if not isinstance(v, str) or len(v) > n:
            errors.append(f"{path}: {key}는 {n}글자 이하 문자열이어야 해요")
    if not pet.get("name"):
        errors.append(f"{path}: name이 필요해요")
    if pet.get("species", "cat") != "cat":
        errors.append(f"{path}: 아직은 cat만 있어요")
    if pet.get("breed") not in BREEDS:
        errors.append(f"{path}: 알 수 없는 품종 {pet.get('breed')!r}")
    outfit = pet.get("outfit", {})
    if not isinstance(outfit, dict):
        errors.append(f"{path}: outfit은 객체여야 해요")
    else:
        for slot, allowed in OUTFITS.items():
            if outfit.get(slot, "") not in allowed:
                errors.append(f"{path}: 알 수 없는 옷 {outfit.get(slot)!r}")
    print(f"확인: {path}")

if errors:
    for e in errors:
        print(f"::error::{e}")
    sys.exit(1)
print("모든 펫 파일이 괜찮아요!")
