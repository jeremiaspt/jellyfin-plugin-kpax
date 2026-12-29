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
    # Exercise touch events in a mobile Chromium viewport, including the
    # delegated itemAction contract used by Jellyfin Web without a Play overlay.
    for width in (390, 820):
        mobile = browser.new_page(viewport={"width": width, "height": 900},
                                  has_touch=True, is_mobile=True)
        mobile.set_default_timeout(3000)
        mobile.route("https://test.invalid/**", lambda route: route.fulfill(
            content_type="text/html", body='<meta name="viewport" content="width=device-width">'
            '<style>.cardImageContainer,.cardText a,button{display:block;padding:12px}</style>'
            '<main class="itemsContainer"></main>'))
        mobile.goto("https://test.invalid/")
        mobile.evaluate("""html => {
            const grid=document.querySelector('main');
            grid.innerHTML=html;
            grid.querySelectorAll('a,button').forEach(el=>el.classList.add('itemAction'));
            grid.querySelector('[data-id=free] .cardOverlayButton').remove();
            window.calls=[];
            grid.addEventListener('click',e=>{
                const el=e.target.closest('.itemAction');
                if(!el)return;
                calls.push([el.closest('.card').dataset.id,el.dataset.action]);
                e.preventDefault();
            });
        }""", card("free", "KPAX.TV FREE", "play") + card("pro", "KPAX.TV PRO", "play")
           + card("other", "Other", "play"))
        mobile.add_script_tag(path=str(Path(__file__).with_name("menu.js")))
        mobile.wait_for_selector(".kpaxArt", state="attached")

        def tap(key, selector, expected):
            mobile.locator(f'[data-id="{key}"] {selector}').tap()
            mobile.wait_for_function("document.querySelector('[data-id=free] a').dataset.action==='link'")
            assert mobile.evaluate("calls.splice(0)") == [[key, expected]]
            assert not mobile.evaluate("location.hash")

        for key in ["free", "pro"]:
            tap(key, ".cardImageContainer", "play")
            tap(key, ".cardText a", "play")
            tap(key, "[data-action=favorite]", "favorite")
        tap("other", ".cardImageContainer", "link")
        mobile.locator("main").evaluate("el=>el.classList.add('withMultiSelect')")
        tap("free", ".cardText a", "link")
        mobile.close()
        print("Mobile card taps OK", width)
    # TV layout in Web 10.10.7 uses the entire card as an itemAction button.
    tv = browser.new_page(viewport={"width":1280, "height":720})
    tv.set_default_timeout(3000)
    tv.route("https://tv.invalid/**", lambda route: route.fulfill(
        content_type="text/html", body='<main class="itemsContainer"></main>'))
    tv.goto("https://tv.invalid/")
    tv.evaluate("""() => {
        const grid=document.querySelector('main');
        grid.innerHTML=['FREE','PRO','Movie'].map(id=>
          '<button class="card itemAction" data-id="'+id+'" data-type="Video" data-action="link" aria-label="'+
          (id==='Movie'?id:'KPAX.TV '+id)+'"><div class="cardImageContainer"></div></button>').join('');
        window.calls=[];
        grid.addEventListener('click',e=>{
            const el=e.target.closest('.itemAction');
            calls.push([el.dataset.id,el.dataset.action]);
            e.preventDefault();
        });
        window.ApiClient={accessToken:()=>'test',getUrl:x=>'/'+x,getCurrentUserId:()=>'lab'};
        HTMLImageElement.prototype.decode=undefined;
        Element.prototype.toggleAttribute=undefined;
    }""")
    import base64
    tv.route("https://tv.invalid/Kpax/preview/*", lambda route: route.fulfill(
        content_type="image/png", headers={"X-KPAX-Live":"1" if route.request.url.endswith("free") else "0"},
        body=base64.b64decode("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAFgAI/ScL1WQAAAABJRU5ErkJggg==")))
    tv.add_script_tag(path=str(Path(__file__).with_name("menu.js")))
    tv.wait_for_selector("[data-id=FREE] .kpaxArt[data-live] img", state="attached")
    tv.wait_for_selector("[data-id=PRO] .kpaxArt:not([data-live]) img", state="attached")
    for key in ["FREE", "PRO", "Movie"]:
        tile=tv.locator(f"[data-id={key}]")
        tile.focus()
        tv.keyboard.press("Enter")
        assert tv.evaluate("calls.splice(0)") == [[key,"link" if key=="Movie" else "play"]]
    tv.close()
    print("TV OK, live preview and offline image OK")
    browser.close()
    print("Legacy Web channel clicks OK")
