'use strict';

const test=require('node:test');
const assert=require('node:assert/strict');
const covers=require('../native3/lamp-lenses.cjs');
const panes=require('../native3/glass-panes.cjs');

const bounds=[-1,-2,-.4,1,2,1.1];
const dimensions=[2,4,1.5];

function sheet(id,name,[x,y,z],width,height,extra={}){
  const left=x-width/2,right=x+width/2,bottom=z-height/2,top=z+height/2;
  return {id,name,material:'',role:'玻璃',link:'chassis',alphaMode:'BLEND',alpha:.5,
    positions:Float32Array.of(left,y,bottom,right,y,bottom,right,y,top,left,y,top),
    normals:Float32Array.of(0,-1,0,0,-1,0,0,-1,0,0,-1,0),
    indices:Uint32Array.of(0,1,2,0,2,3),bounds:[left,y,bottom,right,y,top],...extra};
}

const rear=(name='example_rearglass')=>sheet('rear',name,[0,-1.58,.48],1.32,.31);
const emitter=(x=.55,y=-1.50,z=.48)=>sheet('emitter'+x,'Tail lamp emitter',[x,y,z],.14,.12,
  {role:'车灯',alphaMode:'OPAQUE',alpha:1,lampEmitter:true});
const lens=(name,extra)=>sheet('lens',name,[.55,-1.64,.48],.2,.16,extra);

// Multiple disconnected rectangles in one imported material primitive.
function batch(name,...pieces){
  const positions=Float32Array.from(pieces.flatMap(p=>[...p.positions]));
  const normals=Float32Array.from(pieces.flatMap(p=>[...p.normals]));
  const indices=Uint32Array.from(pieces.flatMap((p,i)=>[...p.indices].map(v=>v+i*4)));
  const bounds=pieces[0].bounds.map((_,i)=>(i<3?Math.min:Math.max)(...pieces.map(p=>p.bounds[i])));
  return {...pieces[0],id:'rear',name,positions,normals,indices,bounds};
}
const half=(side,y=-1.58,z=.48)=>sheet('half','',[side*.335,y,z],.65,.31);

test('rear glass overlapping an emitter remains an independently classified windscreen',()=>{
  for(const name of ['example_rearglass','Rear Glass','rear-glass','body.REAR_GLASS.001','rear.glass']){
    const glass=rear(name),indices=glass.indices.slice(),parts=[emitter(),glass];
    const report=covers.prepare(parts,bounds);
    assert.deepEqual(report.parts,[],name);
    assert.equal(parts[1].role,'玻璃');
    assert.deepEqual(parts[1].indices,indices);
    const glazing=panes.classify(parts,dimensions,'sedan',[]);
    assert.equal(glazing.panes.get('windscreen_r')[0].id,glass.id);
  }
  const materialOnly={...rear('Mesh'),material:'Rear_Glass'};
  assert.deepEqual(covers.prepare([emitter(),materialOnly],bounds).parts,[]);
});

test('rear lamps with glass labels use the cover route',()=>{
  for(const [name,extra,reason='optical'] of [
    ['Rear light glass',{role:'车灯'}],
    ['Rear light glass',{},'overlap'],
    ['Rear glass',{role:'车灯'}],
    ['Tail lamp rear glass',{}],
  ]){
    const light=lens(name,extra),parts=[emitter(),light];
    const report=covers.prepare(parts,bounds);
    assert.deepEqual(report.parts,[{id:'lens',role:'cover',reason,faces:2,coverFaces:2,split:false}],name);
  }
});

test('an actual lens island can still be separated from shared rear glass geometry',()=>{
  const window=rear(),cover=lens('Integrated rear lens');
  const shared=batch(window.name,window,cover);
  const parts=[emitter(),shared];
  const report=covers.prepare(parts,bounds);
  assert.deepEqual(report.parts,[{id:'rear',role:'cover',reason:'islands',faces:4,coverFaces:2,split:true}]);
  assert.deepEqual(parts.slice(1).map(p=>[p.id,p.role]),[['rear','玻璃'],['rear@cover','车灯']]);
  assert.deepEqual(parts[1].positions,window.positions);
  assert.deepEqual(parts[2].positions,cover.positions);
  assert.deepEqual(parts[2].coverRemainder,window.indices);
});

test('wide lens and light labels still require and accept a projected emitter',()=>{
  for(const [name,material] of [['Rear Glass Lens',''],['rear_glass light',''],['rear.glass','Lens'],
    ['Body','Rear_Glass_Light'],['NotRearGlass',''],['Rear','glass']]){
    const glass={...rear(name),material};
    assert.deepEqual(covers.prepare([glass],bounds).parts,[],name);
    const report=covers.prepare([emitter(),glass],bounds);
    assert.equal(report.parts[0]?.reason,'overlap',name+' '+material);
    assert.equal(glass.coverRole,'cover');
  }
});

test('a narrow-height light bar and a front sheet cannot qualify as a rear windscreen',()=>{
  for(const [y,h] of [[-1.58,.08],[1.58,.31]]){
    const glass=sheet('bar','Rear Glass',[0,y,.48],1.32,h);
    const report=covers.prepare([emitter(.55,Math.sign(y)*1.5),glass],bounds);
    assert.equal(report.parts[0]?.reason,'overlap');
  }
});

test('a centre seam survives two overlapping emitters with or without a separate lens island',()=>{
  for(const name of ['rear glass','hatch_rearglass.001','Rear Window'])for(const mixed of [false,true]){
    const lensIsland=lens('Lens');
    const shared=mixed?batch(name,half(1),lensIsland,half(-1)):batch(name,half(-1),half(1));
    const positions=shared.positions.slice(),indices=shared.indices.slice();
    const parts=[emitter(-.55),emitter(),shared];
    const report=covers.prepare(parts,bounds);
    assert.deepEqual(shared.positions,positions);
    assert.deepEqual(shared.indices,indices);
    if(mixed){
      assert.deepEqual(report.parts,[{id:'rear',role:'cover',reason:'islands',faces:6,coverFaces:2,split:true}]);
      assert.deepEqual(parts[3].positions,lensIsland.positions);
      assert.deepEqual(parts[3].coverRemainder,indices.filter((_,i)=>i<6||i>=12));
    }else assert.deepEqual(report.parts,[]);
    const pane=panes.classify(parts,dimensions,'sedan',[]).panes.get('windscreen_r');
    assert.equal(pane?.[0].id,'rear',name);
    assert.equal(pane[0].indices.length,12);
  }
});

test('a separated lens pair is not a divider when offset in width, depth or height',()=>{
  for(const [left,right] of [
    [sheet('l','',[-.56,-1.58,.48],.4,.22),sheet('r','',[.56,-1.58,.48],.4,.22)],
    [half(-1,-1.72),half(1)],
    [half(-1,-1.58,.25),half(1)]
  ]){
    const glass=batch('rear glass',left,right);
    const report=covers.prepare([emitter(-.55,-1.5,(left.bounds[2]+left.bounds[5])/2),emitter(),glass],bounds);
    assert.equal(report.parts[0]?.coverFaces,4);
    assert.equal(glass.coverRole,'cover');
  }
});

test('explicit cover and exclusion choices keep their precedence',()=>{
  for(const mode of ['auto','assist','off'])for(const role of ['cover','exclude','core','housing'])
  for(const glass of [rear(),batch('Rear Glass',half(-1),half(1),lens('Lens'))]){
    const parts=[emitter(),glass];
    const report=covers.prepare(parts,bounds,{mode,parts:{rear:role}});
    assert.deepEqual(report.parts.map(p=>[p.id,p.role,p.reason]),[['rear',role,'manual']]);
    assert.equal(parts.length,2);
    assert.equal(parts[1].role,role==='exclude'?'玻璃':'车灯');
  }
});
