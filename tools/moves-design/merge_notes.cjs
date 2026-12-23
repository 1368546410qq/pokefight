const fs=require('fs'); const path=require('path');
const DIR='D:/projects/pokefight/tools/moves-design';
const batchFiles=fs.readdirSync(path.join(DIR,'batches')).filter(f=>/^batch_\d+\.json$/.test(f)).sort();
const need=new Set();
for(const bf of batchFiles){ for(const x of JSON.parse(fs.readFileSync(path.join(DIR,'batches',bf),'utf8'))) need.add(x.id); }
const merged={}; const bad=[]; const files=fs.readdirSync(path.join(DIR,'bespoke')).filter(f=>/^batch_\d+\.json$/.test(f)).sort();
for(const file of files){
  let data; try{ data=JSON.parse(fs.readFileSync(path.join(DIR,'bespoke',file),'utf8')); }catch(e){ bad.push(file+': parse error '+e.message); continue; }
  for(const [k,v] of Object.entries(data)){
    if(!need.has(k)){ bad.push(file+': unknown id '+k); continue; }
    if(typeof v!=='string'||v.trim().length<15||/[\r\n]/.test(v)){ bad.push(file+': bad value '+k); continue; }
    if(merged[k]!==undefined) bad.push('duplicate id '+k); merged[k]=v.trim();
  }
  console.log(file, Object.keys(data).length);
}
const missing=[...need].filter(id=>merged[id]===undefined);
console.log('merged', Object.keys(merged).length, 'of', need.size, 'missing', missing.length, 'bad', bad.length);
if(bad.length) console.log(bad.slice(0,20).join('\n'));
if(missing.length) console.log('missing sample:', missing.slice(0,20).join(', '));
if(missing.length===0 && bad.length===0){ fs.writeFileSync(path.join(DIR,'notes_bespoke.json'), JSON.stringify(merged,null,1)); console.log('WROTE notes_bespoke.json'); }
