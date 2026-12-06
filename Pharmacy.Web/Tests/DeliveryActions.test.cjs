const test=require('node:test'),assert=require('node:assert/strict'),vm=require('node:vm'),fs=require('node:fs'),path=require('node:path');
const code=fs.readFileSync(path.join(__dirname,'../wwwroot/js/site.js'),'utf8');
function setup(confirmed){
 const button={disabled:true},handlers={},search={},options=[{value:'',textContent:'Select'},{value:'a',textContent:'Ahmed Driver 0101'},{value:'b',textContent:'Mona Driver 0102'}];
 const form={dataset:{deliveryConfirm:'Confirm delivery?'},querySelector:()=>button,addEventListener:(name,fn)=>handlers[name]=fn};
 const assignment={querySelector:()=>({addEventListener:(name,fn)=>search[name]=fn}),querySelectorAll:()=>options};
 let calls=0;
 vm.runInNewContext(code,{document:{querySelectorAll:selector=>selector==='[data-driver-assignment]'?[assignment]:selector==='[data-delivery-confirm]'?[form]:[]},window:{confirm:message=>{assert.equal(message,'Confirm delivery?');calls++;return confirmed;}}});
 return {button,handlers,search,options,calls:()=>calls};
}
test('delivery button is enabled only when confirmation handler is installed',()=>{const app=setup(true);assert.equal(app.button.disabled,false);let prevented=false;app.handlers.submit({preventDefault:()=>prevented=true});assert.equal(app.calls(),1);assert.equal(prevented,false);});
test('declining confirmation prevents delivery submission',()=>{const app=setup(false);let prevented=false;app.handlers.submit({preventDefault:()=>prevented=true});assert.equal(prevented,true);});
test('driver search filters by name or phone and preserves selected value',()=>{const app=setup(true);app.search.input({target:{value:'0102'}});assert.equal(app.options[1].hidden,true);assert.equal(app.options[2].hidden,false);app.options[1].selected=true;app.search.input({target:{value:'mona'}});assert.equal(app.options[1].hidden,false);});
