from pathlib import Path
from playwright.sync_api import sync_playwright


def card(key, title, action, kind="Video"):
    return f"""<div class="card" data-id="{key}" data-type="{kind}">
      <a class="itemAction cardImageContainer" href="#details" data-action="link">image</a>
      <div class="cardOverlayContainer itemAction" data-action="link">overlay
        <button class="cardOverlayButton cardOverlayFab-primary" data-action="{action}"><span>Play</span></button>
        <button data-action="favorite"><span>Favorite</span></button>
      </div>
      <div class="cardText"><a data-action="link" href="#details">{title}</a></div>
    </div>"""


with sync_playwright() as pw:
    browser = pw.chromium.launch()
    page = browser.new_page()
    page.route("https://test.invalid/**", lambda route: route.fulfill(
        content_type="text/html", body="<main></main>"))
    page.goto("https://test.invalid/")
    page.add_script_tag(path=str(Path(__file__).with_name("menu.js")))
    page.evaluate("""html => {
        document.querySelector('main').innerHTML=html;
        window.events=[];
        document.addEventListener('click',e=>{
            e.preventDefault();
            events.push(e.target.closest('[data-action]')?.dataset.action);
        });
    }""", card("free", "KPAX.TV FREE", "play") + card("pro", "KPAX.TV PRO", "resume", "ChannelVideoItem")
       + card("other", "Other", "play") + card("library", "KPAX.TV", "play", "Channel"))
    page.wait_for_selector(".kpaxArt", state="attached")

    def check(key, selector, expected, options=None):
        target = page.locator(f'[data-id="{key}"] {selector}')
        target.dispatch_event("click", options or {})
        assert page.evaluate("events.splice(0)") == [expected], (key, selector)

    for key, action in [("free", "play"), ("pro", "resume")]:
        for selector in [".cardImageContainer", ".cardOverlayContainer", ".cardText a", "button.cardOverlayButton span"]:
            check(key, selector, action)
        check(key, "[data-action=favorite] span", "favorite")
        check(key, ".cardText a", "link", {"ctrlKey": True})
    for key in ["other", "library"]:
        check(key, ".cardImageContainer", "link")
    page.locator("main").evaluate("e=>e.classList.add('withMultiSelect')")
    check("free", ".cardImageContainer", "link")
    page.locator("main").evaluate("e=>e.classList.remove('withMultiSelect')")
    page.locator("[data-id=free] button.cardOverlayButton").evaluate("e=>e.remove()")
    check("free", ".cardText a", "link")
    browser.close()
    print("Legacy Web channel clicks OK")
