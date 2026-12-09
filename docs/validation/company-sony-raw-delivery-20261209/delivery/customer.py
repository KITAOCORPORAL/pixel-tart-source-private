"""Fresh desktop customer replay for two same-name ARW assets.
The browser only confirms the card whose converted preview matches B's reference.
"""
from __future__ import annotations
import argparse, hashlib, io, json, os, time
from pathlib import Path
from urllib.parse import urlparse
from PIL import Image, ImageChops, ImageStat
from playwright.sync_api import expect, sync_playwright


def require(ok: bool, message: str):
    if not ok:
        raise RuntimeError(message)


def rgb(source):
    with Image.open(source) as image:
        return image.convert("RGB")


def digest(image):
    return hashlib.sha256(image.tobytes()).hexdigest()


def source_digest(path: Path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def mae(a, b):
    if b.size != a.size:
        b = b.resize(a.size, Image.Resampling.LANCZOS)
    return sum(ImageStat.Stat(ImageChops.difference(a, b)).mean) / 3


def reference(case: Path, label: str):
    folder = case / label
    raw = sorted([p for p in folder.iterdir() if p.suffix.lower() in {".arw", ".cr2", ".cr3", ".nef", ".dng"}])
    require(raw, f"{label}: source RAW missing")
    # The launcher may expose an audit-only converted sRGB preview beside the RAW
    # or in sources/. The RAW remains the only product input.
    preview_roots = [folder, case / "sources"]
    previews = []
    for root in preview_roots:
        if root.is_dir():
            previews.extend(p for p in root.iterdir() if p.suffix.lower() in {".jpg", ".jpeg", ".png", ".tif", ".tiff"}
                            and (p.stem.lower().startswith(label.lower()) or p.parent == folder))
    require(previews, f"{label}: converted preview missing")
    return raw[0], rgb(previews[0])


def customer(case: Path, chrome: Path, endpoint: str):
    invitation = case / "private" / "invitation"
    require(invitation.exists(), "customer invitation missing")
    link = invitation.read_text(encoding="utf-8-sig").strip()
    require(link.startswith(endpoint.rstrip("/") + "/"), "invitation belongs to another loopback service")
    invitation.unlink()
    raw_a, ref_a = reference(case, "A")
    raw_b, ref_b = reference(case, "B")
    with sync_playwright() as pw:
        browser = pw.chromium.launch(executable_path=str(chrome), headless=True,
                                     args=["--no-proxy-server", "--disable-background-networking"])
        try:
            page = browser.new_page(viewport={"width": 1200, "height": 820}, is_mobile=False, has_touch=False)
            page.set_default_timeout(25000)
            previews = {}
            def on_response(response):
                if response.status == 200 and response.url.rstrip("/").endswith("/preview"):
                    previews[response.url.split("/")[-2]] = response
            page.on("response", on_response)
            page.goto(link, wait_until="domcontentloaded")
            expect(page.get_by_alt_text("选片预览")).to_have_count(2)
            page.wait_for_function("[...document.querySelectorAll('article.card img')].filter(i => i.naturalWidth > 0).length === 2")
            cards = page.locator("article.card").evaluate_all("""cards => cards.map(c => {
                const img = c.querySelector('img');
                const checkbox = c.querySelector('input[type=checkbox]');
                return { id: checkbox.dataset.assetId, blob: img.src.startsWith('blob:'), size: [img.naturalWidth, img.naturalHeight] };
            })""")
            checks = page.locator("article.card input[type=checkbox]")
            expect(checks).to_have_count(2)
            rows = []
            for card in cards:
                require(card["id"] in previews, f"preview response missing for {card['id']}")
                encoded = previews[card["id"]].body()
                image = rgb(io.BytesIO(encoded))
                require(card["blob"] and list(image.size) == card["size"], "preview is not the displayed converted image")
                rows.append({"imageId": card["id"], "size": list(image.size),
                             "encodedSHA256": hashlib.sha256(encoded).hexdigest(),
                             "decodedRGB": digest(image), "maeToA": mae(image, ref_a),
                             "maeToB": mae(image, ref_b)})
            a, b = sorted(range(2), key=lambda i: rows[i]["maeToA"])
            require(rows[a]["maeToA"] < .20 * max(rows[a]["maeToB"], 1e-9), "A preview identity is ambiguous")
            require(rows[b]["maeToB"] < .20 * max(rows[b]["maeToA"], 1e-9), "B preview identity is ambiguous")
            for i in range(2):
                expect(checks.nth(i)).not_to_be_checked()
            checks.nth(b).check()
            expect(page.locator("#status")).to_have_text("选择已保存")
            page.get_by_role("button", name="确认选择并锁定").click()
            expect(page.locator("#receipt")).to_be_visible()
            expect(checks.nth(b)).to_be_checked()
            expect(checks.nth(b)).to_be_disabled()
            expect(checks.nth(a)).not_to_be_checked()
            report = {"browser": browser.version, "realPhone": False, "productUIConfirmation": True,
                      "locked": True, "endpoint": endpoint, "rawSources": {
                          "A": {"path": str(raw_a), "sha256": source_digest(raw_a)},
                          "B": {"path": str(raw_b), "sha256": source_digest(raw_b)}},
                      "images": rows, "AImageId": rows[a]["imageId"], "BImageId": rows[b]["imageId"],
                      "selectedImageIds": [rows[b]["imageId"]]}
            temporary = case / "private" / "browser.tmp"
            temporary.write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
            temporary.replace(case / "browser.json")
        finally:
            browser.close()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("case", type=Path)
    parser.add_argument("chrome", type=Path)
    parser.add_argument("endpoint")
    args = parser.parse_args()
    customer(args.case.resolve(strict=True), args.chrome.resolve(strict=True), args.endpoint)


if __name__ == "__main__":
    main()
