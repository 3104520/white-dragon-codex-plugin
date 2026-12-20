// Only use local data. No API clients, remote reference refresh or prompt collection.
import {join} from 'node:path'
import {existsSync} from 'node:fs'
import {stdin} from 'node:process'

// The SDK also supports online reference banks. The plugin must stay offline.
globalThis.fetch = async () => { throw new Error('Offline only') }

function dayKey(date) {
  return [date.getFullYear(), String(date.getMonth()+1).padStart(2,'0'), String(date.getDate()).padStart(2,'0')].join('-')
}
async function archive() {
  const path = join(process.env.APPDATA, 'Token Monitor', 'session-usage-archive.sqlite')
  if (!existsSync(path)) return {error:'missing'}
  const {DatabaseSync} = await import('node:sqlite')
  const db = new DatabaseSync(path,{readOnly:true,allowExtension:false})
  try {
    db.exec('PRAGMA query_only=ON; PRAGMA busy_timeout=900; PRAGMA temp_store=MEMORY')
    const now = new Date()
    const days = Array.from({length:30},(_,i)=> {
      const d=new Date(now)
      d.setDate(d.getDate()-i)
      return dayKey(d)
    })
    // Select numeric fields and model counts only. Keep titles, project paths and session IDs out of the result.
    // A live "today" bucket is normally rolled into days only after midnight.
    // Handle overlap during rollover by selecting the newer snapshot, never summing both.
    const rows = db.prepare(`WITH buckets AS (
      SELECT s.session_key AS id, json_extract(s.entry_json,'$.client') AS client,
        d.key AS day, json_extract(d.value,'$.session') AS metrics,
        json_extract(d.value,'$.capturedAt') AS updated, 0 AS live
      FROM sessions s, json_each(s.entry_json,'$.days') d
      UNION ALL
      SELECT session_key, json_extract(entry_json,'$.client'),
        coalesce(json_extract(entry_json,'$.periodWindows.today.day'),json_extract(entry_json,'$.day')),
        json_extract(entry_json,'$.periods.today'),
        coalesce(json_extract(entry_json,'$.periodWindows.today.capturedAt'),json_extract(entry_json,'$.capturedAt')), 1
      FROM sessions WHERE json_type(entry_json,'$.periods.today')='object'
    ), ranked AS (
      SELECT *, row_number() OVER (PARTITION BY id,day ORDER BY julianday(updated) DESC,live DESC) AS priority
      FROM buckets WHERE day BETWEEN ? AND ? AND json_extract(metrics,'$.totalTokens') >= 0
    ) SELECT client,day,updated, json_extract(metrics,'$.totalTokens') AS total,
        json_extract(metrics,'$.inputTokens') AS input,
        json_extract(metrics,'$.outputTokens') AS output,
        json_extract(metrics,'$.cacheReadTokens') AS cached,
        json_extract(metrics,'$.cacheWriteTokens') AS written,
        json_extract(metrics,'$.reasoningTokens') AS reasoning,
        json_extract(metrics,'$.costUsd') AS cost,
        json_extract(metrics,'$.timedOutputTokens') AS timedTokens,
        json_extract(metrics,'$.timedDurationMs') AS duration,
        json_extract(metrics,'$.messageCount') AS messages,
        json_extract(metrics,'$.models') AS models
      FROM ranked WHERE priority=1`).all(days.at(-1),days[0])
    const periods = []
    for(const n of [1,7,30])for(const onlyCodex of [true,false]){
      const part=rows.filter(r=>r.day>=days[n-1]&&(!onlyCodex||r.client==='codex'))
      const sums={}, models=new Map(), clients=new Map()
      for(const field of ['total','input','output','cached','written','reasoning','messages','cost','timedTokens','duration'])
        sums[field]=part.reduce((s,r)=>s+(Number(r[field])||0),0)
      for (const row of part){
        clients.set(row.client,(clients.get(row.client)||0)+Number(row.total||0))
        for(const [k,v] of Object.entries(JSON.parse(row.models||'{}')||{}))
          if(Number.isSafeInteger(v)&&v>0)models.set(k,(models.get(k)||0)+v)
      }
      const top=m=>Array.from(m,([name,tokens])=>({name:String(name).slice(0,100),tokens})).sort((a,b)=>b.tokens-a.tokens)
      periods.push({...sums,days:n,onlyCodex,entries:part.length,costKnown:part.length>0&&part.every(r=>r.cost!=null),
        models:top(models),clients:top(clients),updated:part.map(r=>r.updated).sort().at(-1),
        trend:days.slice(0,n).reverse().map(day=>({day,total:part.reduce((s,r)=>s+(r.day===day?Number(r.total||0):0),0)}))})
    }
    return {periods}
  } finally { db.close() }
}
async function score() {
  const {loadDetector,parseNumbers}=await import('./lmfpd.mjs')
  const detector=await loadDetector({source:import.meta.dirname})
  let data=''
  for await (const chunk of stdin.setEncoding('utf8')) {
    data+=chunk
    if(data.length>40000)return {error:'input'}
  }
  const replies=JSON.parse(data)
  if(!Array.isArray(replies)||replies.length<1||replies.length>3)return {error:'input'}
  const seen=new Set()
  for(const r of replies){
    if(!Number.isInteger(r.expected_count)||r.expected_count<80||r.expected_count>1000)return {error:'input'}
    const numbers=parseNumbers(r.text)
    if(numbers.length<Math.max(80,Math.ceil(.55*r.expected_count)))return {error:'short'}
    const key=numbers.join(',')
    if(seen.has(key))return {error:'duplicate'}
    seen.add(key)
  }
  const a=detector.analyze(replies)
  if(!a.results.length)return {error:a.decision}
  return {decision:a.decision,bank:detector.builtAt,size:a.results.length,
    rows:a.results.slice(0,5).map(r=>({name:r.display_name,p:r.probability}))}
}
async function questions() {
  const {generateChallenges}=await import('./lmfpd.mjs')
  return {questions:generateChallenges(3).map(({expected_count,prompt})=>({expected_count,prompt}))}
}
try {
  const mode=process.argv[2]
  const result=mode==='archive'?await archive():mode==='score'?await score():mode==='questions'?await questions():{error:'input'}
  console.log(JSON.stringify(result))
} catch {console.log(JSON.stringify({error:'unavailable'}))}
