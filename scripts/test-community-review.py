import importlib.util,json,re,unittest
from pathlib import Path
p=Path(__file__).with_name('approve-community-feedback.py');spec=importlib.util.spec_from_file_location('review',p);review=importlib.util.module_from_spec(spec);spec.loader.exec_module(review)
class ReviewTests(unittest.TestCase):
 def setUp(self):self.data={'revision':1,'entries':[{'game':'Grand Theft Auto VI','source':'Hello.','arabic':'أهلًا','reviewed':True}]}
 def sentence(self):return dict(kind='sentence',game='GTA6',source='Hello.',arabic='مرحبًا.',reason='Reviewed exact dialogue')
 def test_approval_is_required(self):
  with self.assertRaises(ValueError):review.apply_review(self.data,self.sentence(),False)
 def test_alias_replaces_existing_entry_without_mutating_input(self):
  out=review.apply_review(self.data,self.sentence(),True);self.assertEqual(len(out['entries']),1);self.assertEqual(out['entries'][0]['game'],'Grand Theft Auto VI');self.assertEqual(out['revision'],2);self.assertEqual(self.data['revision'],1)
 def test_unknown_or_credential_fields_are_rejected(self):
  for edit in [dict(extra='unexpected'),dict(reason='AIza'+'x'*30)]:
   row=self.sentence();row.update(edit)
   with self.assertRaises(ValueError):review.apply_review(self.data,row,True)
 def test_phrase_is_reviewed_data_with_optional_meaning(self):
  row=dict(kind='phrase',id='hurry',game='*',source_phrase='haul ass',bad_arabic='اسحب المؤخرة',replacement='أسرع',reason='Reviewed idiom',source_meaning='hurry up');out=review.apply_review(self.data,row,True);self.assertTrue(out['rules'][0]['reviewed']);self.assertEqual(out['rules'][0]['source_meaning'],'hurry up')
 def test_pending_selection_never_bypasses_explicit_approval(self):
  identifier='a'*24;document={'groups':[dict(id=identifier,status='pending',proposed='مرحبًا.',approval_candidate=self.sentence())]};candidate=review.resolve_feedback(document,identifier)
  with self.assertRaises(ValueError):review.apply_review(self.data,candidate,False)
  self.assertEqual(review.apply_review(self.data,candidate,True)['revision'],2)
 def test_missing_or_already_published_group_cannot_be_approved(self):
  with self.assertRaises(ValueError):review.resolve_feedback({'groups':[]},'a'*24)
  with self.assertRaises(ValueError):review.resolve_feedback({'groups':[dict(id='a'*24,status='published',proposed='مرحبًا.')]},'a'*24)
class BundledCorpusTests(unittest.TestCase):
 def test_reviewed_data_platform_parity_and_export(self):
  root=Path(__file__).resolve().parents[1];canonical=(root/'community/reviewed-dialogue.json').read_bytes()
  self.assertEqual(canonical,(root/'android/phone/src/main/assets/reviewed-dialogue.json').read_bytes())
  data=json.loads(canonical);self.assertGreaterEqual(data['revision'],14)
  seen={}
  for row in data['entries']:
   self.assertIs(row['reviewed'],True);self.assertNotEqual(row['game'],'*')
   self.assertRegex(row['arabic'],r'[\u0600-\u06ff]')
   self.assertNotRegex(row['source']+' '+row['arabic'],r'AIza[A-Za-z0-9_-]{25,}|sk-[A-Za-z0-9_-]{20,}|(?:ghp_|github_pat_)[A-Za-z0-9_]{15,}|[\w.+-]+@[\w.-]+\.[A-Za-z]{2,}')
   key=(row['game'].casefold(),' '.join(row['source'].casefold().replace('’',"'").split()))
   if key in seen:self.assertEqual(seen[key],row['arabic'])
   seen[key]=row['arabic']
  self.assertTrue(all(r.get('reviewed') is True for r in data.get('rules',[])))
  pack=json.loads((root/'community/packs/ArabicGames-GTA6-Reviewed-Pack.json').read_bytes())
  self.assertIs(pack['reviewed_only'],True)
  self.assertEqual(pack['lines'],{e['source']:e['arabic'] for e in data['entries'] if e['game']=='Grand Theft Auto VI'})
if __name__=='__main__':unittest.main()
