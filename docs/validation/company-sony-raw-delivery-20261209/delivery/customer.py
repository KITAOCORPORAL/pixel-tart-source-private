"""Fresh desktop customer replay for two same-name ARW assets.
The browser only confirms the card whose converted preview matches B's reference.
"""
from __future__ import annotations
import argparse, hashlib, io, json, base64, os, sys
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from pixels import display, difference, output_image, texture
from PIL import Image


def require(ok: bool, message: str):
    if not ok:
        raise RuntimeError(message)


def rgb(source):
    with Image.open(source) as image:
        return image.convert("RGB")


def digest(image):
    return hashlib.sha256(image.tobytes()).hexdigest()


def source_digest(path: Path):
    with path.open("rb") as file:
        return hashlib.file_digest(file,"sha256").hexdigest()


def capture_locked_card(page, case, label, asset_id, response):
    # This screenshot includes the letterboxing imposed by the real page's CSS.
    # Save the actual response separately so that layout and JPEG compression can be measured independently.
    directory = case / 'composition'
    directory.mkdir(exist_ok=True)
    check = page.locator(f'input[data-asset-id="{asset_id}"]')
    card = page.locator('article.card').filter(has=check)
    image = card.locator('img')
    image.evaluate('img => img.decode()')
    geometry = image.evaluate('''img => {
        const r = img.getBoundingClientRect(), style = getComputedStyle(img);
        const c = img.closest('article').getBoundingClientRect();
        return {imageBox: [r.x,r.y,r.width,r.height],cardBox: [c.x,c.y,c.width,c.height],
            natural: [img.naturalWidth,img.naturalHeight], fit: style.objectFit, position: style.objectPosition,
            border: [style.borderLeftWidth,style.borderTopWidth,style.borderRightWidth,style.borderBottomWidth],
            padding: [style.paddingLeft,style.paddingTop,style.paddingRight,style.paddingBottom],
            deviceScale: window.devicePixelRatio};
    }''')
    geometry.update(label=label, imageId=asset_id, selected=check.is_checked(), locked=check.is_disabled())
    image.screenshot(path=str(directory / f'{label}-browser-element.png'), scale='css')
    card.screenshot(path=str(directory / f'{label}-browser-card.png'), scale='css')
    (directory / f'{label}-browser-response.jpg').write_bytes(response.body())
    (directory / f'{label}-browser-geometry.json').write_text(json.dumps(geometry, indent=2)+'\n', encoding='utf-8')


def reference(case: Path, label: str):
    raw=case/'sources'/label/'FRAME.ARW'
    if label=='B':
        control=output_image(case/'approved-control')
    else:
        # Only use the current product's already-published A render. Its original
        # identity is determined by source digest before reading either online ID.
        workspace=json.loads((case/'runtime/OnlineSelection/workspace.json').read_bytes())
        candidates=[]
        for asset in workspace['Assets']:
            image=Path(asset['LocalSourcePath'])
            receipt=json.loads(Path(str(image)+'.kitao-export.json').read_bytes())
            if receipt['SourceHash'].lower()==source_digest(raw): candidates.append(image)
        require(len(candidates)==1,'cannot identify A render by RAW hash')
        control=candidates[0]
    require(raw.is_file(), f'{label} original RAW missing')
    return raw, display(control, 1600)


def customer(case: Path, chrome: Path, endpoint: str):
    try:
        from playwright.sync_api import expect, sync_playwright
    except ModuleNotFoundError:
        # An isolated host can stage Playwright beside its individual case folders.
        sys.path.insert(0,str(case.parent / 'python-deps'))
        from playwright.sync_api import expect, sync_playwright
    invitation = case / "private" / "invitation"
    require(invitation.exists(), "customer invitation missing")
    link = invitation.read_text(encoding="utf-8-sig").strip()
    require(link.startswith(endpoint.rstrip("/") + "/"), "invitation belongs to another loopback service")
    invitation.unlink()
    raw_a, ref_a = reference(case, "A")
    raw_b, ref_b = reference(case, "B")
    scenes={k:display(case/'reference'/(k+'-decoded.png')) for k in 'AB'}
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
                # Verify the displayed canvas, using Chrome color conversion and downsampling.
                canvas_data=page.locator('article.card').nth(len(rows)).locator('img').evaluate("""img => {const canvas=document.createElement('canvas');canvas.width=img.naturalWidth;canvas.height=img.naturalHeight;canvas.getContext('2d',{colorSpace:'srgb'}).drawImage(img,0,0);return canvas.toDataURL('image/png').split(',')[1]}""")
                canvas=rgb(io.BytesIO(base64.b64decode(canvas_data)))
                rows.append({"imageId": card["id"], "canvasSRGB":digest(canvas), "size": list(image.size),
                             "sceneCorrelationA":texture(canvas,scenes['A']),"sceneCorrelationB":texture(canvas,scenes['B']),
                             "encodedSHA256": hashlib.sha256(encoded).hexdigest(),
                             "decodedRGB": digest(image), "maeToA": difference(canvas, ref_a,same_photo=False),
                             "maeToB": difference(canvas, ref_b,same_photo=False)})
            a, b = sorted(range(2), key=lambda i: rows[i]['sceneCorrelationB']-rows[i]['sceneCorrelationA'])
            require(rows[a]['sceneCorrelationA']>max(.4,rows[a]['sceneCorrelationB']+.12), 'A preview identity is ambiguous')
            require(rows[b]['sceneCorrelationB']>max(.4,rows[b]['sceneCorrelationA']+.12), 'B preview identity is ambiguous')
            for i, reference_image in ((a,ref_a),(b,ref_b)):
                w,h=rows[i]['size'];rw,rh=reference_image.size
                require(abs(w-h*rw/rh)<=2,'displayed preview has incorrect orientation or aspect ratio')
            for i in range(2):
                expect(checks.nth(i)).not_to_be_checked()
            checks.nth(b).check()
            expect(page.locator("#status")).to_have_text("选择已保存")
            page.get_by_role("button", name="确认选择并锁定").click()
            expect(page.locator("#receipt")).to_be_visible()
            expect(checks.nth(b)).to_be_checked()
            expect(checks.nth(b)).to_be_disabled()
            expect(checks.nth(a)).not_to_be_checked()
            if os.environ.get('SONY_COMPOSITION') == '1':
                for label, index in (('A', a), ('B', b)):
                    asset_id = rows[index]['imageId']
                    capture_locked_card(page, case, label, asset_id, previews[asset_id])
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
