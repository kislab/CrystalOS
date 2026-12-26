// The window on a Mac: osascript -l JavaScript ui.js <folder>
// Shows ui.html, passes the file "state" to it and writes its answers to the file "answer".
ObjC.import('Cocoa');ObjC.import('WebKit');
function read(path){const s=$.NSString.stringWithContentsOfFileEncodingError(path,$.NSUTF8StringEncoding,null);return s.isNil()?'':ObjC.unwrap(s)}
function write(path,text){$(text).writeToFileAtomicallyEncodingError(path,true,$.NSUTF8StringEncoding,null)}
function run(argv){
  const dir=argv[0],app=$.NSApplication.sharedApplication,area=$.NSMakeRect(0,0,960,560);
  app.setActivationPolicy(0);
  const win=$.NSWindow.alloc.initWithContentRectStyleMaskBackingDefer(area,1|2|4,2,false);
  win.releasedWhenClosed=false;win.title='Crystal OS · USB-Stick erstellen';win.titlebarAppearsTransparent=true;
  win.appearance=$.NSAppearance.appearanceNamed('NSAppearanceNameDarkAqua');win.backgroundColor=$.NSColor.colorWithSRGBRedGreenBlueAlpha(12/255,12/255,14/255,1);
  const web=$.WKWebView.alloc.initWithFrameConfiguration(area,$.WKWebViewConfiguration.alloc.init);
  web.loadHTMLStringBaseURL($(read(dir+'/ui.html')),$());win.contentView=web;win.center;
  app.finishLaunching;win.makeKeyAndOrderFront($());app.activateIgnoringOtherApps(true);
  let last='',title='',closable=true;
  while(true){
    const e=app.nextEventMatchingMaskUntilDateInModeDequeue(4294967295,$.NSDate.dateWithTimeIntervalSinceNow(.1),'kCFRunLoopDefaultMode',true);
    if(!e.isNil())app.sendEvent(e);
    const t=ObjC.unwrap(web.title)||'';
    if(t!==title&&/^#[1-9]/.test(t)){title=t;write(dir+'/answer',t.slice(1)+'\n')}
    if(!title)continue; // the page is not there yet
    const s=read(dir+'/state');
    if(s&&s!==last){
      let state;try{state=JSON.parse(s)}catch(x){continue}
      last=s;if(state.quit)return;
      web.evaluateJavaScriptCompletionHandler($('update('+JSON.stringify(state)+')'),$());
      // While the stick is being written, only the button in the window stops the work.
      if((state.page!==2)!==closable){closable=state.page!==2;win.styleMask=closable?1|2|4:1|4}
    }
    if(!win.isVisible&&!win.isMiniaturized&&!app.isHidden){write(dir+'/answer','999999 close\n');return}
  }
}
