from pathlib import Path
from playwright.sync_api import sync_playwright


html = Path(__file__).with_name('admin.html').read_text(encoding='utf8')
with sync_playwright() as pw:
    browser = pw.chromium.launch()
    for width in (360, 1280):
        page = browser.new_page(viewport=dict(width=width,height=800))
        errors=[]
        page.on('pageerror',lambda e: errors.append(str(e)))
        page.on('dialog',lambda dialog: dialog.accept())
        state=dict(linked=True, restart=False)
        def handle(route):
            req=route.request
            if req.url=='https://lab.invalid/':
                return route.fulfill(content_type='text/html; charset=utf-8',body='<script>window.ApiClient={getUrl:x=>"/"+x,accessToken:()=>"test"}</script>'+html)
            if req.url.endswith('/Kpax/library-art'):
                if state.get('art'):
                    import base64
                    return route.fulfill(content_type='image/jpeg',body=base64.b64decode(state['art']))
                return route.fulfill(status=204)
            if req.url.endswith('/logo.jpg') or req.url.endswith('/brand.png'):
                return route.fulfill(path=Path(__file__).with_name(req.url.split('/')[-1]))
            action=req.url.split('/admin/')[-1]
            if action=='complete':
                data=dict(serverId='demo',active=True,configured=True)
            elif action=='library-art':
                state['art']=req.post_data_json.get('image')
                data=dict(custom=bool(state['art']))
            elif action=='tracearr':
                if req.method=='POST':
                    state['trace']=req.post_data_json['enabled']
                data=dict(enabled=state.get('trace',False))
            elif action=='updates':
                data=dict(running='0.13.0.0',installed='0.13.0.1' if state['restart'] else '0.13.0.0',available='0.13.0.1',history=[dict(version='0.13.0.1',notes='Update')],restart=state['restart'],canInstall=not state['restart'])
            elif action.startswith('associations?'):
                data=dict(rows=[dict(name='Demo',id='demo',ok=True,linked=state['linked'],free=True,fresh=True,display='<img src=x>')],more=False)
            elif action=='associations/demo/pair':
                assert req.method=='POST' and req.post_data_json=={'confirm':True}
                data=dict(code='KPU-ABCDEF012345',seconds=300)
            elif action in ['install/0.13.0.1','associations/demo/unlink']:
                assert req.method=='POST' and req.post_data_json=={'confirm':True}
                if action.startswith('install'):state['restart']=True
                else:state['linked']=False
                data={}
            else:return route.abort()
            route.fulfill(json=data)
        page.route('**/*',handle)
        page.set_default_timeout(3500)
        page.goto('https://lab.invalid/')
        page.wait_for_selector('#kpaxTrace:enabled')
        assert not page.is_checked('#kpaxTrace')
        for expected in [True,False]:
            page.click('#kpaxTrace')
            page.wait_for_selector('#kpaxTrace:enabled')
            assert state['trace']==expected and page.is_checked('#kpaxTrace')==expected
        page.click('#kpaxInstall')
        page.get_by_text('Reinicia o Jellyfin',exact=False).wait_for()
        page.fill('#kpaxSearch','Demo')
        page.click('#kpaxSearchForm button')
        page.wait_for_selector('#kpaxRows button')
        assert page.locator('#kpaxRows img').count()==0
        page.click('#kpaxRows button')
        page.get_by_text('Sem associação',exact=True).wait_for()
        page.click('#kpaxRows button')
        page.wait_for_selector('#kpaxCodes')
        assert 'KPU-ABCDEF012345' in page.input_value('#kpaxCodes')
        page.click('#kpaxHide')
        assert not page.input_value('#kpaxCodes')
        assert not errors and not state['linked'] and state['restart']
        print('admin ok',width,'overflow',page.evaluate('document.documentElement.scrollWidth>innerWidth'))
        state.update(active=False, pending=False,down=False)
        def enroll(route):
            req=route.request
            if req.url.endswith('/Kpax/library-art'):
                if state.get('art'):
                    import base64
                    return route.fulfill(content_type='image/jpeg',body=base64.b64decode(state['art']))
                return route.fulfill(status=204)
            if req.url.endswith('/logo.jpg') or req.url.endswith('/brand.png'):
                return route.fulfill(path=Path(__file__).with_name(req.url.split('/')[-1]))
            action=req.url.split('/admin/')[-1]
            if action=='complete':
                if not state['active']:
                    return route.fulfill(status=403 if state['pending'] else 404)
                return route.fulfill(json=dict(configured=True,active=True))
            if action=='status':
                return route.fulfill(json=dict(configured=False,pending=state['pending'],active=False))
            if action in ('enroll','resume'):
                assert req.method=='POST'
                if action=='enroll':
                    assert req.post_data_json=={'Address':'https://invite.invalid/'}
                else:
                    assert req.post_data_json=={'confirm':True}
                state['pending']=True
                return route.fulfill(json={'code':'KPS-123456ABCDEF','seconds':600})
            return handle(route)
        page.route('**/Kpax/admin/**',enroll)
        page.reload()
        page.wait_for_selector('#kpaxEndpoint')
        assert page.locator('#kpaxEndpoint').get_attribute('type')=='password'
        assert not page.locator('#kpaxAccounts').is_visible()
        page.fill('#kpaxEndpoint','invalid')
        page.click('#kpaxActivate button')
        assert not page.input_value('#kpaxEndpoint')
        assert 'HTTPS' in page.inner_text('#kpaxStatus')
        page.fill('#kpaxEndpoint','https://invite.invalid/')
        page.click('#kpaxActivate button')
        page.wait_for_selector('#kpaxCommand')
        assert not page.input_value('#kpaxEndpoint')
        assert page.inner_text('#kpaxCommand')=='KPS-123456ABCDEF'
        assert not page.evaluate('document.documentElement.scrollWidth>innerWidth')
        page.evaluate("document.getElementById('kpaxSettings').dispatchEvent(new Event('pagehide'))")
        assert not page.text_content('#kpaxCommand')
        page.reload()
        page.click('#kpaxResume')
        page.wait_for_selector('#kpaxCommand')
        state['active']=True
        page.click('#kpaxCheck')
        page.wait_for_selector('#kpaxAccounts')
        assert not page.text_content('#kpaxCommand') and not page.is_visible('#kpaxActivate')
        assert not errors
        print('activation, privacy, resume and approval ok',width)
        page.set_input_files('#kpaxFile',Path(__file__).with_name('brand.png'))
        page.click('#kpaxSaveArt',timeout=4000)
        page.wait_for_function("document.querySelector('#kpaxArtStatus').textContent==='Personalizada'",timeout=4000)
        assert page.eval_on_selector('#kpaxPreview','im=>im.naturalWidth')==1280
        page.click('#kpaxResetArt')
        page.wait_for_function("document.querySelector('#kpaxArtStatus').textContent.startsWith('Automático')",timeout=4000)
        assert not state['art'] and not errors
        page.close()
    browser.close()
