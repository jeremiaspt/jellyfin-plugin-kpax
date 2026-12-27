"""Render the Jellyfin tile with the unmodified project logo."""
from pathlib import Path
from playwright.sync_api import sync_playwright

base = Path(__file__).resolve().parent
with sync_playwright() as pw:
    browser = pw.chromium.launch()
    page = browser.new_page(viewport={"width": 1280, "height": 720})
    page.route("https://brand.invalid/brand.png", lambda r: r.fulfill(path=base / "brand.png"))
    page.set_content("""<!doctype html><style>
    body { margin:0; background:black }
    img { display:block; width:100vw; height:100vh; object-fit:contain }
    </style><img src="https://brand.invalid/brand.png" alt="KPAX.tv">""")
    page.evaluate("document.querySelector('img').decode()")
    page.screenshot(path=str(base / "logo.jpg"), quality=95)
    browser.close()
