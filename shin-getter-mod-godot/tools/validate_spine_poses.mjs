// Pass the existing local review toolkit directory (contains node_modules) and its native/ folder.
import fs from 'node:fs';
import {createRequire} from 'node:module';
import {pathToFileURL} from 'node:url';
import {resolve} from 'node:path';
import assert from 'node:assert/strict';
const [base,destination] = process.argv.slice(2);
const require=createRequire(resolve(base,'package.json'));
const modern=await import(pathToFileURL(require.resolve('@esotericsoftware/spine-core')));
const {TextureAtlas,settings}=require('@pixi-spine/base'), legacy=require('@pixi-spine/runtime-3.8');
const {BaseTexture}=require('@pixi/core');
settings.yDown=false;
const read=p=>fs.readFileSync(p,'utf8');
const tags={getter_one:'qa25c',getter_two:'qa24a',getter_three:'qa24b',shin_getter_dragon:'qa25a'};
const checks={};
for(const [actor,tag] of Object.entries(tags)){
 const src=resolve(base,'native',tag,actor,'export',actor),dst=resolve(destination,actor,actor);
 const atlas=new TextureAtlas(read(src+'.atlas'),(name,go)=>{
    const file=fs.readFileSync(resolve(src,'..',name));
    const w=file.readUInt32BE(16),h=file.readUInt32BE(20);
    go(BaseTexture.fromBuffer(new Uint8Array(4),w,h,{resolution:1}));
 });
 const source=JSON.parse(read(src+'.json'));
 if(actor==='getter_two'){
   // issue#329: validate against the linear author scales, not the rounded 3.8 export.
   const author=JSON.parse(read(resolve(base,'native',tag,actor,actor+'.json')));
   for(const bone of ['thigh_near','foot_near']){
     const keys=source.animations.idle.bones[bone].scale;
     const original=author.animations.idle.bones[bone].scale;
     assert.equal(keys.length,original.length);
     source.animations.idle.bones[bone].scale=keys.map(({time},i)=>({
       time:time??0,x:original[i].x,y:original[i].y
     }));
   }
 }
 const data=new legacy.SkeletonJson(new legacy.AtlasAttachmentLoader(atlas)).readSkeletonData(source);
 const a=new modern.TextureAtlas(read(dst+'.atlas.txt'));
 for(const page of a.pages){
    const img=fs.readFileSync(resolve(dst,'..',page.name));
    assert.equal(page.width,img.readUInt32BE(16)); assert.equal(page.height,img.readUInt32BE(20));
    page.setTexture({setFilters(){},setWraps(){}});
 }
 const m=new modern.SkeletonJson(new modern.AtlasAttachmentLoader(a)).readSkeletonData(read(dst+'.spjson'));
 const old=new legacy.Skeleton(data), now=new modern.Skeleton(m);
 // The legacy exports predate issue#343. Account for exactly the approved extra tracks.
 const rays=['saint_dragon_roar','getter_will','getter_ray_overflow','getter_nova'];
 const extras=actor==='getter_one'?[...rays,...rays.map(k=>'divine_'+k),'divine_form']:actor==='shin_getter_dragon'?rays:[];
 assert.deepEqual(m.animations.map(a=>a.name).sort(),[...data.animations.map(a=>a.name),...extras].sort());
 if(actor==='getter_one')assert(Math.abs(m.findAnimation("divine_form").duration-3.2)<1e-5);
 const sourceKeys=JSON.parse(read(src+'.json')).animations;
 const outputKeys=JSON.parse(read(dst+'.spjson')).animations;
 const report=checks[actor]={clips:{},bones:data.bones.length,pages:a.pages.length};
 for(const anim of data.animations){
   const clip=m.findAnimation(anim.name);
   assert.deepEqual(outputKeys[anim.name].events,sourceKeys[anim.name].events);
   assert(clip && Math.abs(anim.duration-clip.duration)<0.001,actor+'/'+anim.name);
   let vertex=0, max=0,where='',mismatch=0,steps=0,anchor=0;let bounds, at;
   for(let step=0;step<=Math.ceil(clip.duration*60);step++){
     const time=Math.min(clip.duration,step/60);
     old.setToSetupPose();now.setToSetupPose();
     anim.apply(old,-1,time,false,[],1,0,0);
     clip.apply(now,-1,time,false,[],1,modern.MixBlend.setup,modern.MixDirection.mixIn);
     old.updateWorldTransform();now.updateWorldTransform(modern.Physics.update);
     steps++;
     for(let j=0;j<old.drawOrder.length;j++){
       const s=old.drawOrder[j],u=now.drawOrder[j];
       if(s.attachment?.name!==u.attachment?.name || s.data.name!==u.data.name || Math.abs(s.color.a-u.color.a)>0.012)mismatch++;
       if(!s.attachment || !u.attachment || s.color.a < 0.001) continue;
       const obj=s.attachment, dest=u.attachment,v=[],w=[];
       if(obj.triangles){
         obj.computeWorldVertices(s,0,obj.worldVerticesLength,v,0,2);
         dest.computeWorldVertices(u,0,dest.worldVerticesLength,w,0,2);
       } else {
         obj.updateOffset(); obj.computeWorldVertices(s.bone,v,0,2);
         dest.computeWorldVertices(u,w,0,2);
       }
       assert(v.length===w.length && v.length>=6);
       for(let z=0;z<v.length;z++){
         const err=Math.abs(v[z]-w[z]);
         if(!Number.isFinite(err))throw Error('non-finite vertex '+actor+anim.name);
         if(err>vertex)vertex=err;
       }
     }
     for(let j=0;j<old.bones.length;j++){
       const b=old.bones[j],c=now.bones[j],e=Math.hypot(b.worldX-c.worldX,b.worldY-c.worldY);
       assert(Number.isFinite(e)); if(e>max){max=e;where=b.data.name;at=time}
       if(b.data.name.startsWith("socket_"))anchor=Math.max(anchor,e);
     }
     if(anim.name==='idle'&&!step)bounds=now.getBoundsRect();
   }
   const stats=report.clips[anim.name]={steps,vertex,seconds:clip.duration,mismatch,max,where,at,anchor,bounds};
   assert(!mismatch && max<0.02 && vertex<0.02 && anchor<0.02, actor+'/'+anim.name+JSON.stringify(stats));
 }
}
const clips=Object.values(checks).flatMap(a=>Object.values(a.clips));
assert.equal(clips.length,65);
console.log('PASS',clips.length,'clips;',clips.reduce((n,c)=>n+c.steps,0),'samples');
fs.writeFileSync(process.argv[4] ?? 'poses.json',JSON.stringify(checks,null,2));
