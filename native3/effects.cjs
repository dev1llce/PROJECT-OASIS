'use strict';
const assert=require('node:assert/strict');
const V=require('./workshop.cjs');
const diode=require('./diode-strip.cjs');
const led=require('./lamp-led.cjs');
const types={paint:0x4aa38282,low:0x476ac73a,lamp:0x03b27476,trim:0x389206d1,glass:0xfa9cc069};
const abi={paint:'d85ed935e93800c8',low:'d85ed935e93800c8',lamp:'d85ed935e93800c8',trim:'b853709f00848796',glass:'acee0541c8de9e14'};
const signature={paint:[360,576,23,98],low:[360,576,23,98],lamp:[360,576,23,98],trim:[392,536,14,83],glass:[408,584,18,90]};
const effects=Object.keys(types);
// Optional layouts are independent of the five always-present materials.
abi.diodeStrip=diode.abi;
signature.diodeStrip=diode.signature;
abi.ledFloor=led.abi;
signature.ledFloor=led.signature;
function validate(name,rule){
  const [offset,len,n,k]=signature[name];
  assert.equal(rule.keys.length,2*k+2);
  assert.equal(rule.uniforms.length,(offset-8)/4);
  assert.equal(rule.slots.length,n);
  assert(rule.keys.concat(rule.uniforms).every(x=>Number.isInteger(x)&&x>=0&&x<=0xffffffff));
  assert.equal(V.vise.hashBytes(new Uint8Array(Uint32Array.from(rule.keys).buffer)),abi[name]);
  assert(rule.slots.every(x=>!x||(/^[a-f0-9]{16}$/.test(x[0])&&Number.isInteger(x[1]))));
  return len;
}
function emit(a,draw,rules,cfg={}){
  const lens=require('./lens-shader.cjs'),tints=lens.shades(cfg.lamps);
  const names=effects.concat(tints.map(()=>'trim'));
  const slots=diode.slotsFor(cfg);
  assert(names.length===slots.dynamicIndex,'incorrect first lamp slot');
  if(cfg.diodeStrip){
    assert(cfg.level==='hi'||cfg.level==='mid','invalid strip tier');
    if(slots.dynamic)names.push('diodeStrip');
    if(slots.led)names.push('ledFloor');
  }
  const optical=cfg.tubeCover?names.push('trim')-1:-1;
  const interior=require('./interior-plan.cjs');
  const passes=interior.passes(cfg.appearance,cfg.level);
  const custom=names.length;
  const layers=cfg.level==='mid'?2:1;
  const pane=require('./interior-pane.cjs');
  for(let j=0;j<layers;j++)for(const key of passes)names.push(key===interior.displayKey?'display':pane.is(key)?'trim':j||cfg.level==='base'?'low':'paint');
  const first=names.length;
  const atlas=require('./atlas-shader.cjs');
  const extra=cfg.artRefs?atlas.passes(cfg.appearance,cfg.parts,cfg.level).map(cabin=>{
    const p=cabin&&cfg.appearance?.cabinNative?.profiles.find(r=>require('./cabin-native.cjs').mode(r)===cabin);
    return atlas.atlasRules(rules,cfg.artRefs,!!cabin,p);
  }):[];
  const levels=cfg.level==='mid'?['paint','low']:[cfg.level==='base'?'low':'paint'];
  names.push(...levels.flatMap(name=>extra.map(()=>name)));
  const sg=a.alloc(64),table=a.alloc(8*names.length);
  a.link(draw+16,sg);a.link(sg+16,table);a.word(sg+24,names.length);a.word(sg+26,names.length);
  for(const [i,name] of names.entries()){
    const entry=i>=custom&&i<first?passes[(i-custom)%passes.length]:null;
    if(name==='display'){
      const display=require('./interior-display.cjs');
      a.link(table+8*i,display.emit(a,cfg.artRefs,display.ruleFor(cfg.appearance)));continue;
    }
    const strip=name==='diodeStrip'?diode:name==='ledFloor'?led:null;
    const rule=pane.is(entry)?pane.rule(entry,cfg.appearance,rules.trim):
      entry?require('./interior-render.cjs').rule(entry,cfg.level,Math.floor((i-custom)/passes.length),cfg.artRefs,rules[name].keys):
      strip===led?led.ruleFor(cfg.lamps):strip?strip.rule:i===optical?
      require('./lamp-optics-material.cjs').coverRule(rules.trim):
      i>=first?extra[(i-first)%extra.length][name]:i>=effects.length?lens.withTint(rules.trim,tints[i-effects.length]):rules[name];
    const len=validate(name,rule),sh=a.alloc(64),d=a.alloc(len),t=d+signature[name][0],info=a.alloc(rule.keys.length*4);
    a.link(table+8*i,sh);a.dword(sh,strip?strip.effect:types[name]);a.dword(sh+4,0x6d657461);
    a.link(sh+8,d);a.link(d,d+8);a.link(sh+16,t);a.link(sh+32,info);
    // The two-sided stock variation uses a shared effect. Colour stream
    // 12 distinguishes the exterior (0) and interior (1) in separate draws.
    if(name==='glass')a.dword(sh+24,2);
    const transparent=name==='glass'||name==='trim';
    a.word(sh+56,transparent?256:0);a.word(sh+58,len);a.dword(sh+60,transparent?0xff02:0xff01);
    rule.keys.forEach((x,j)=>a.dword(info+4*j,x));rule.uniforms.forEach((x,j)=>a.dword(d+8+4*j,x));
    rule.slots.forEach((val,j)=>{
      if(!val)return;
      const obj=a.alloc(80),prefix=a.alloc(16),tag=a.alloc(16);
      a.link(t+j*8,obj);a.dword(obj+16,0x980);a.link(obj+48,tag);
      a.dword(obj+60,0x10001);a.dword(obj+64,0x100ff);a.dword(obj+68,0x10000);
      a.long(prefix,6);a.dword(prefix+8,val[1]);a.link(tag,prefix+5);a.long(tag+8,BigInt('0x'+val[0]));
    });
  }
}
function material(part,level){
  if(part.diodeStrip){
    assert(part.diodeStrip===true&&part.role==='车灯'&&diode.supports(part.lampName)&&
      (part.tubeFloor||/^drlight_[lr]f$/.test(part.lampName))&&
      !part.lampHousing&&!part.sourceLens&&!part.lampLens&&!part.paintable&&!part.badgeUV&&!part.pane&&
      !part.nativePaint&&!part.sourceAtlas,'invalid daytime strip surface');
    if(part.ledFloor){
      assert(part.tubeFloor&&/^drlight_[lr]f$/.test(part.lampName),'emissive floor requires a daytime channel');
      return {index:diode.index,effect:led.effect};
    }
    return {index:diode.index,effect:diode.effect};
  }
  if(part.pane){
    assert(part.role==='玻璃'&&!part.badgeUV&&!part.sourceAtlas&&
      (part.paneSide===0||part.paneSide===1),'invalid pane material or side');
    return {index:effects.indexOf('glass'),effect:types.glass};
  }
  // 0x389206d1 uses a transparent pass in the live renderer. Opaque
  // materials use the body shader, independently of the paint selector.
  if(part.sourceLens)assert(part.role==='车灯'&&part.lampHousing&&!part.paintable&&!part.lampU&&!part.badgeUV,
    'invalid source lamp cover surface');
  if(part.sourceLens)return {index:part.lensShader??3,effect:types.trim};
  const key=part.lampLens?'trim':part.role==='玻璃'?'glass':part.role==='车灯'&&!part.lampHousing&&level!=='base'?'lamp':
    level==='base'?'low':'paint';
  return {index:effects.indexOf(key),effect:types[key]};
}
module.exports={emit,material,types};
