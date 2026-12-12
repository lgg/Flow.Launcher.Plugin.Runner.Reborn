'use strict';
const {test}=require('node:test');
const assert=require('node:assert/strict');
const {createHash}=require('node:crypto');
const {publishVerifiedRelease}=require('./publish-release.cjs');
const source='a'.repeat(40), zip=Buffer.from('verified package'),expectedHash=createHash('sha256').update(zip).digest('hex');
const name='Flow.Launcher.Plugin.Runner.Reborn.zip',digest='sha256:'+expectedHash;
function fixture({tag=null,release=null,assets=[],failUpload=false}={}) {
  let uploads=0,updates=0,deletes=0;
  const response=data=>({data});
  const notFound=()=>Object.assign(new Error('missing'),{status:404});
  const repos={
    listReleases:async()=>response(release?[release]:[]),
    createRelease:async input=>response(release={id:1,...input,html_url:'release'}),
    listReleaseAssets:async()=>response(assets),
    uploadReleaseAsset:async input=>{
      uploads++;
      if(failUpload)throw new Error('upload interrupted');
      assert.deepEqual(input.data,zip);
      assets.push({id:9,name,state:'uploaded',size:zip.length,digest});
      return response(assets.at(-1));
    },
    deleteReleaseAsset:async input=>{deletes++;assets=assets.filter(a=>a.id!==input.asset_id);},
    updateRelease:async input=>{updates++;tag??=release.target_commitish;return response(release={...release,...input});}
  };
  const git={getRef:async()=>{if(!tag)throw notFound();return response({object:{type:'commit',sha:tag}});}};
  const github={rest:{repos,git},paginate:async(method,args)=>(await method(args)).data};
  return {run:()=>publishVerifiedRelease({github,repo:{owner:'owner',repo:'repo'},version:'3.1.2',source,allowedTag:source,zip,expectedHash}),
    state:()=>({release,tag,uploads,updates,deletes}),retry:()=>{failUpload=false;}};
}
test('new release remains draft until verified upload; retry is idempotent',async()=>{
  const f=fixture({failUpload:true});
  await assert.rejects(f.run(),/interrupted/);assert.equal(f.state().release.draft,true);
  f.retry();await f.run();assert.equal(f.state().release.draft,false);assert.equal(f.state().tag,source);
  await f.run();assert.equal(f.state().uploads,2);assert.equal(f.state().updates,1);
});
test('existing verified tag and published partial release can be resumed',async()=>{
  const f=fixture({tag:source,release:{id:1,tag_name:'v3.1.2',draft:false,prerelease:false}});
  await f.run();assert.equal(f.state().uploads,1);assert.equal(f.state().updates,0);
});
test('refuse wrong tag or conflicting asset without destructive changes',async()=>{
  const bad=fixture({tag:'b'.repeat(40)});await assert.rejects(bad.run(),/unverified source/);
  const f=fixture({tag:source,release:{id:1,tag_name:'v3.1.2',draft:false,prerelease:false},
    assets:[{id:7,name,state:'uploaded',size:zip.length,digest:'sha256:wrong'}]});
  await assert.rejects(f.run(),/refusing to overwrite/);assert.equal(f.state().uploads,0);assert.equal(f.state().deletes,0);
});
test('recover only own draft starter placeholder',async()=>{
  const f=fixture({release:{id:1,tag_name:'v3.1.2',draft:true,prerelease:false,target_commitish:source,
    body:'<!-- reborn-verified-source: '+source+'; '+digest+' -->'},assets:[{id:7,name,state:'starter',size:0}]});
  await f.run();assert.equal(f.state().deletes,1);assert.equal(f.state().uploads,1);
});
