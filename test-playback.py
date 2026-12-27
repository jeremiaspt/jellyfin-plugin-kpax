from playwright.sync_api import sync_playwright
from pathlib import Path
import base64

html = """<title>Netflin</title><video></video><div class="card" data-id="channel" data-type="Video">
<div class="cardImageContainer"></div><span class="cardText">KPAX.TV FREE</span>
<span class="playedIndicator">Visto</span></div>
<div class="card" data-id="movie" data-type="Video"><div class="cardImageContainer"></div>
<span class="cardText">Filme</span><span class="playedIndicator">Visto</span></div>"""
with sync_playwright() as pw:
    browser = pw.chromium.launch()
    page = browser.new_page()
    page.set_default_timeout(4000)
    live = False
    def respond(route):
        if route.request.url.endswith('/notice'):
            return route.fulfill(json={'message':'Teste FREE'})
        if '/preview/' in route.request.url:
            return route.fulfill(content_type='image/png',headers={'X-KPAX-Live':'1' if live else '0','X-KPAX-Media-Origin':'https://media.invalid'},body=base64.b64decode('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAFgAI/ScL1WQAAAABJRU5ErkJggg=='))
        route.fulfill(content_type='text/html',body=html)
    page.route('https://test.invalid/**',respond)
    page.goto('https://test.invalid/')
    page.evaluate("window.ApiClient={accessToken:()=>'test',getUrl:x=>'/'+x,getCurrentUserId:()=>'lab'}")
    page.add_script_tag(path=str(Path(__file__).with_name('menu.js')))
    page.wait_for_selector('.kpaxArt img',state='attached')
    assert page.locator('.kpaxArt img').evaluate('e=>[getComputedStyle(e).objectFit,getComputedStyle(e).backgroundColor]')==['contain','rgb(0, 0, 0)']
    assert not page.locator('[data-id=channel] .playedIndicator').is_visible()
    assert page.locator('[data-id=movie] .playedIndicator').is_visible()
    hint = page.locator('link[rel="preconnect"][crossorigin="anonymous"][href="https://media.invalid"]')
    assert hint.count() == 0
    live = True
    page.evaluate("document.querySelector('.card').dataset.id='live-channel'")
    page.evaluate("document.body.appendChild(document.createElement('span'))")
    hint.wait_for(state='attached')
    assert hint.count() == 1
    page.clock.install()
    page.locator('video').dispatch_event('playing')
    page.get_by_text('Teste FREE',exact=False).wait_for()
    page.evaluate("window.savedApi=window.ApiClient; window.ApiClient=null")
    page.clock.fast_forward(31000)
    assert page.get_by_role('alert').is_visible()
    page.clock.fast_forward(4500)
    assert not page.get_by_role('alert').count()
    page.evaluate('window.ApiClient=window.savedApi')
    for action in ['v.remove()', 'v.hidden=true', 'location.hash="home"']:
        page.evaluate("()=>{document.querySelector('video')?.remove();document.body.appendChild(document.createElement('video'))}")
        page.locator('video').dispatch_event('playing')
        page.get_by_role('alert').wait_for()
        page.evaluate('()=>{const v=document.querySelector("video");'+action+'}')
        page.get_by_role('alert').wait_for(state='detached')
    print('Offline, watched indicator and player notice OK')
    browser.close()
