// node tools/validate_issue_343.mjs <Spine toolkit dir> <approved review.json>
// Offline only. Compare actual 4.2 skeletons with the selected rigs at 60 Hz.
import fs from 'node:fs';
import {createRequire} from 'node:module';
import {resolve, dirname} from 'node:path';
import {pathToFileURL, fileURLToPath} from 'node:url';
import assert from 'node:assert/strict';

const [base, reviewFile] = process.argv.slice(2);
const require = createRequire(resolve(base, 'package.json'));
const spine = await import(pathToFileURL(require.resolve('@esotericsoftware/spine-core')));
const read = file => fs.readFileSync(file, 'utf8');
const review = JSON.parse(read(reviewFile));
const root = resolve(dirname(fileURLToPath(import.meta.url)), '../animations/combat/shin_getter');
const host = {one:'getter_one', dragon:'shin_getter_dragon', divine:'getter_one'};
const cache = new Map();
function skeleton(file, atlasFile) {
    if (!cache.has(file)) {
        const atlas = new spine.TextureAtlas(read(atlasFile));
        for (const page of atlas.pages) {
            const img = fs.readFileSync(resolve(dirname(atlasFile),page.name));
            assert.equal(img.readUInt32BE(16),page.width);
            assert.equal(img.readUInt32BE(20),page.height);
            page.setTexture({setFilters(){}, setWraps(){}});
        }
        cache.set(file,new spine.SkeletonJson(new spine.AtlasAttachmentLoader(atlas)).readSkeletonData(read(file)));
    }
    return new spine.Skeleton(cache.get(file));
}
function pose(s, clip, time) {
    s.setToSetupPose();
    clip.apply(s,-1,time,false,[],1,spine.MixBlend.setup,spine.MixDirection.mixIn);
    s.updateWorldTransform(spine.Physics.update);
}
function compare(a,b) {
    for (let i=0;i<a.bones.length;i++) {
        const u=a.bones[i], v=b.bones[i];
        assert.equal(u.data.name,v.data.name);
        for(const key of ['worldX','worldY','a','b','c','d'])
            assert(Math.abs(u[key]-v[key]) < 1e-5, u.data.name+' '+key);
    }
    for(let i=0;i<a.drawOrder.length;i++) {
        const x=a.drawOrder[i], y=b.drawOrder[i];
        assert.equal(x.data.name,y.data.name);
        assert.equal(x.attachment?.name,y.attachment?.name);
        assert.equal(x.color.a,y.color.a);
    }
}
let count=0;
const seen=new Set();
for (const {shape,card,revision,fx} of review.checked_outputs) {
    const id=shape+'/'+card;
    assert(!seen.has(id));
    seen.add(id);
    const nova=card==='getter_nova' && shape!=='divine';
    assert.equal(revision,nova ? (shape==='one'?6:8) : 1);
    assert.equal(fx,nova?6:1);
    const actor=host[shape], stem=resolve(root,actor,actor);
    const ref=review.rigs[shape].rig;
    const actual=skeleton(stem+'.spjson',stem+'.atlas.txt');
    const selected=skeleton(resolve(review.roots['R'+ref.v],ref.path),stem+'.atlas.txt');
    const clip=actual.data.findAnimation((shape==='divine'?'divine_':'')+card);
    const original=selected.data.findAnimation(card);
    const effects=skeleton(resolve(root,'card_rays',nova?'nova.spjson':'rays.spjson'),
                           resolve(root,'card_rays/rays.atlas.txt'));
    const light=effects.data.findAnimation(card);
    assert.equal(clip.duration,original.duration);
    assert(clip.duration>1.9 && clip.duration<4.4);
    const steps=Math.ceil(clip.duration*60);
    let peak=0;
    for(let step=0;step<=steps;step++) {
        const t=Math.min(clip.duration,step/60);
        pose(actual,clip,t);
        pose(selected,original,t);
        compare(actual,selected);
        pose(effects,light,t);
        for(const anchor of ['core','enemy','path',...(nova?[]:['hand'])])
            assert(effects.findBone(anchor));
        for(const socket of ['fx_chest',shape==='dragon'?'grip_near':'grip_far'])
            assert(Number.isFinite(actual.findBone(socket).worldX));
        const lit=effects.slots.filter(s=>s.attachment && s.color.a>0.001).length;
        if(!step || step===steps) assert.equal(lit,0,id+' residual');
        peak=Math.max(peak,lit);
        count++;
    }
    assert(peak>0,id);
    console.log(id,'R'+revision,'FX R'+fx,steps+1,'poses, peak',peak);
}
assert.equal(seen.size,12);
console.log('PASS',seen.size,'clips,',count,'poses. Offline only.');
