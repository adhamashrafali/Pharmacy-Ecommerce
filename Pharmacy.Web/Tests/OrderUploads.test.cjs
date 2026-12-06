const test = require('node:test');
const assert = require('node:assert/strict');
const vm = require('node:vm');
const fs = require('node:fs');
const path = require('node:path');
function setup() {
 class Element {
  constructor(tag){this.tag=tag;this.children=[];this.handlers={};this.files=[];}
  addEventListener(name,fn){this.handlers[name]=fn;}
  append(...nodes){this.children.push(...nodes);}
  replaceChildren(){this.children=[];}
  setCustomValidity(message){this.validation=message;}
  reportValidity(){return !this.validation;}
 }
 const input=new Element('input'),preview=new Element('div'),win=new Element('window');
 const container={querySelector:selector=>selector==='input[type=file]'?input:preview};
 const revoked=[];let next=0;
 const document={documentElement:{lang:'en'},querySelectorAll:selector=>selector==='[data-image-upload]'?[container]:[],createElement:tag=>new Element(tag)};
 class Transfer {constructor(){this.files=[];this.items={add:file=>this.files.push(file)};}}
 vm.runInNewContext(fs.readFileSync(path.join(__dirname,'../wwwroot/js/order-workflows.js'),'utf8'),{document,window:win,DataTransfer:Transfer,URL:{createObjectURL:()=>`blob:${++next}`,revokeObjectURL:url=>revoked.push(url)}});
 return {input,preview,win,revoked,choose(files){input.files=files;input.handlers.change();}};
}
const png=name=>({name,type:'image/png',size:100});
test('multiple images accumulate and removal updates the actual submitted FileList',()=>{
 const x=setup();x.choose([png('one.png'),png('two.png')]);assert.equal(x.input.files.length,2);assert.equal(x.preview.children.length,2);
 x.choose([png('three.png')]);assert.equal(x.input.files.length,3);
 const remove=x.preview.children[1].children.at(-1);assert.equal(remove.type,'button');remove.handlers.click();
 assert.deepEqual(Array.from(x.input.files,f=>f.name),['one.png','three.png']);assert.equal(x.preview.children.length,2);assert.ok(x.revoked.length>=5);
});
test('file type, size and count validation survives removal',()=>{
 const x=setup();x.choose([{name:'bad.svg',type:'image/svg+xml',size:10}]);assert.ok(x.input.validation);assert.equal(x.preview.children[0].children[0].tag,'figcaption');
 x.preview.children[0].children.at(-1).handlers.click();assert.equal(x.input.validation,'');assert.equal(x.input.files.length,0);
 x.choose(Array.from({length:6},(_,i)=>png(`${i}.png`)));assert.ok(x.input.validation);x.preview.children[0].children.at(-1).handlers.click();assert.equal(x.input.validation,'');
 const y=setup();y.choose([{name:'large.png',type:'image/png',size:6*1024*1024}]);assert.ok(y.input.validation);
});
test('file names are text and preview object URLs are revoked on page exit',()=>{
 const x=setup();x.choose([png('<img onerror=alert(1)>.png')]);const figure=x.preview.children[0];assert.equal(figure.children[1].textContent,'<img onerror=alert(1)>.png');x.win.handlers.pagehide();assert.ok(x.revoked.includes('blob:1'));
});
