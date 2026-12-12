'use strict';
const {createHash}=require('node:crypto');
const assetName='Flow.Launcher.Plugin.Runner.Reborn.zip';
const hash=data=>createHash('sha256').update(data).digest('hex');
async function tagTarget(github,repo,tag) {
  let obj;
  try {obj=(await github.rest.git.getRef({...repo,ref:'tags/'+tag})).data.object;}
  catch(e){if(e.status===404)return null;throw e;}
  for(let i=0;i<5 && obj.type==='tag';i++)
    obj=(await github.rest.git.getTag({...repo,tag_sha:obj.sha})).data.object;
  if(obj.type!=='commit')throw new Error('Unsupported tag target');
  return obj.sha;
}
async function publishVerifiedRelease({github,repo,version,source,allowedTag,zip,expectedHash}) {
  if(!/^\d+\.\d+\.\d+$/.test(version)||!(/^[a-f0-9]{40}$/i.test(source))||
     !(/^[a-f0-9]{40}$/i.test(allowedTag))||!Buffer.isBuffer(zip)||!zip.length||
     hash(zip)!==String(expectedHash).toLowerCase())throw new Error('Invalid verified release input');
  const tag='v'+version, digest='sha256:'+hash(zip);
  const marker='<!-- reborn-verified-source: '+source+'; '+digest+' -->';
  const releases=(await github.paginate(github.rest.repos.listReleases,{...repo,per_page:100})).filter(r=>r.tag_name===tag);
  if(releases.length>1)throw new Error('Ambiguous release tag');
  let release=releases[0];
  const target=await tagTarget(github,repo,tag);
  if(target && target!==source && target!==allowedTag)throw new Error('Existing tag points to unverified source');
  if(release) {
    if(release.prerelease)throw new Error('Existing prerelease requires owner review');
    if(!target && (!release.draft || release.target_commitish!==source || !release.body?.includes(marker)))
      throw new Error('Unverified existing release without tag');
  } else {
    release=(await github.rest.repos.createRelease({...repo,tag_name:tag,target_commitish:source,
      name:tag,body:marker,generate_release_notes:true,draft:true,prerelease:false})).data;
  }
  async function assets() {
    return await github.paginate(github.rest.repos.listReleaseAssets,{...repo,release_id:release.id,per_page:100});
  }
  async function verified(asset) {
    if(asset.state!=='uploaded'||asset.size!==zip.length)return false;
    if(asset.digest)return asset.digest.toLowerCase()===digest;
    const response=await github.rest.repos.getReleaseAsset({...repo,asset_id:asset.id,headers:{accept:'application/octet-stream'}});
    if(Buffer.isBuffer(response.data))return hash(response.data)===hash(zip);
    if(response.data instanceof ArrayBuffer)return hash(Buffer.from(response.data))===hash(zip);
    return false;
  }
  let matches=(await assets()).filter(a=>a.name===assetName);
  if(matches.length>1)throw new Error('Duplicate release ZIP assets');
  if(matches.length && !(await verified(matches[0]))) {
    const asset=matches[0];
    // Delete only the documented zero-byte failed-upload placeholder in our
    // own draft, not any uploaded or externally managed asset.
    if(!release.draft || !release.body?.includes(marker) || asset.state!=='starter' || asset.size!==0)
      throw new Error('Existing release ZIP differs; refusing to overwrite');
    await github.rest.repos.deleteReleaseAsset({...repo,asset_id:asset.id});
    matches=[];
  }
  if(matches.length===0) {
    await github.rest.repos.uploadReleaseAsset({...repo,release_id:release.id,name:assetName,data:zip,
      headers:{'content-type':'application/zip','content-length':zip.length}});
  }
  const final=(await assets()).filter(a=>a.name===assetName);
  if(final.length!==1||!(await verified(final[0])))throw new Error('Uploaded ZIP could not be verified');
  // Never publish a draft until the asset itself is verified. For a partially
  // published older release, a missing asset can be filled without rebuilding.
  if(release.draft) {
    const currentTarget=await tagTarget(github,repo,tag);
    if(currentTarget && currentTarget!==source && currentTarget!==allowedTag)throw new Error('Tag changed during publication');
    release=(await github.rest.repos.updateRelease({...repo,release_id:release.id,draft:false,prerelease:false})).data;
  }
  const publishedTarget=await tagTarget(github,repo,tag);
  if(release.draft||release.prerelease||!publishedTarget||(publishedTarget!==source&&publishedTarget!==allowedTag))
    throw new Error('Publication did not produce the verified stable release');
  return release;
}
module.exports={publishVerifiedRelease};
