import type { EquipmentPassport } from './equipmentPassportContracts';
import { visibleEquipmentFact,nozzleConfigurationComparison } from './equipmentPassportContracts';

const names = { 'model-key':'Модель',technology:'Технология','firmware-version':'Прошивка · основная MCU', 'nozzle-diameter-mm':'Установленное сопло', 'loaded-material-id':'Материал в принтере','controller-software-version':'Klipper на хосте',
  'configured-nozzle-diameter-mm':'Сопло в настройках Klipper','active-extruder':'Активный экструдер' };
const states = { unknown:'Не определено',reference:'Из каталога',reported:'Сообщено устройством',confirmed:'Подтверждено',conflict:'Есть противоречие',stale:'Данные устарели' };
const sources = { catalog:'Каталог', 'device-report':'Ответ сервиса', 'operator-confirmation':'Оператор', 'verified-adapter':'Проверенный адаптер' };
export function EquipmentPassportView({passport,now,onReview,onInspect,busy=false,targetLabel}:{passport:EquipmentPassport;now:number;onReview?:()=>void;onInspect?:()=>void;busy?:boolean;targetLabel?:string}) {
  const comparison=nozzleConfigurationComparison(passport,now);
  const fields=['model-key','technology','firmware-version','controller-software-version','nozzle-diameter-mm','configured-nozzle-diameter-mm','loaded-material-id','active-extruder'].map(key=>passport.facts.find(f=>f.key===key)!);
  return <section className="equipment-passport" aria-label="Факты об оборудовании" data-passport-target={passport.targetId}>
    <div className="passport-heading"><h4>Что известно</h4><span>Паспорт кандидата</span></div>
    <dl className="passport-facts">{fields.map(fact=>{
      const visible=visibleEquipmentFact(fact,now), evidence=fact.evidence.filter(e=>e.isCurrent),
        expiry=evidence.length?Math.min(...evidence.map(e=>Date.parse(e.expiresAt))):null;
      return <div className="passport-fact" key={fact.key} data-fact-key={fact.key} data-fact-state={visible.state}>
        <dt>{names[fact.key]}</dt><dd><strong>{visible.value?.text??(visible.value?.number!==null&&visible.value?.number!==undefined?`${visible.value.number} мм`:states[visible.state])}</strong>
          {visible.value&&<span className={`fact-state ${visible.state}`}>{visible.state==='confirmed'&&evidence.some(e=>e.kind==='operator-confirmation')&&!evidence.some(e=>e.kind==='verified-adapter')?'Подтверждено пользователем':states[visible.state]}</span>}
          {fact.evidence.length>0&&<details><summary>Источник{expiry&&visible.state!=='stale'?` · до ${new Date(expiry).toLocaleTimeString('ru-RU',{hour:'2-digit',minute:'2-digit',second:'2-digit'})}`:''}</summary>
            {fact.evidence.map(e=><p key={e.sourceId}>{sources[e.kind]} · {e.sourceId}<br/>{e.value.text??`${e.value.number} мм`} · {new Date(e.observedAt).toLocaleTimeString('ru-RU')}{!e.isCurrent?' · отозвано':''}</p>)}
          </details>}
        </dd>
      </div>;
    })}</dl>
    <p className="field-note">Неизвестные поля не заполняются по догадке. Ответ сервиса не подтверждает физический экземпляр.</p>
    {comparison==='different'&&<p className="nozzle-warning" role="status" data-nozzle-comparison="different">Диаметр в настройках Klipper отличается от сведений об установленном сопле. Сверьте сопло и настройки перед подготовкой.</p>}
    {(onReview||onInspect)&&<div className="passport-actions"><p>Настройка Klipper и фактически установленное сопло — разные сведения.{onInspect&&' API-ключ можно ввести в системном окне чтения; для него нужен HTTPS.'}</p><div>
      {onReview&&<button type="button" className="button secondary compact" data-passport-review={passport.targetId} disabled={busy} onClick={onReview} aria-label={`Уточнить сведения: ${targetLabel??'оборудование'}`}>Уточнить сведения</button>}
      {onInspect&&<button type="button" className="button secondary compact" data-equipment-inspect={passport.targetId} disabled={busy} onClick={onInspect} aria-label={`Считать параметры Klipper: ${targetLabel??'оборудование'}`}>Считать параметры Klipper</button>}
    </div></div>}
  </section>;
}
