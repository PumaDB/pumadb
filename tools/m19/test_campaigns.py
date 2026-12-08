import copy
import unittest
from run_native_campaign import validate_events


class CampaignContracts(unittest.TestCase):
    def events(self):
        return [dict(sequence=1,kind='start',detail='soak {}',elapsedMs=0),
                dict(sequence=2,kind='child-start',detail='1 fuzz.test',elapsedMs=0),
                dict(sequence=3,kind='child-end',detail='1 fuzz.test 0 0 0 175',elapsedMs=3600000),
                dict(sequence=4,kind='complete',detail='0 1 0 0',elapsedMs=3600000)]

    def test_default_hour_and_real_cleanup_required(self):
        self.assertEqual(validate_events('soak',self.events()),[])
        for index,key,value in [(3,'elapsedMs',3599999),(2,'detail','1 fuzz.test 0 0 1 175'),
                                (2,'detail','1 fuzz.test 0 1 0 175'),(3,'detail','0 1 1 0'),
                                (1,'detail','1 trans.test'),(2,'sequence',2),(3,'kind','failure')]:
            events=self.events();events[index][key]=value
            with self.subTest(key=key,value=value):self.assertTrue(validate_events('soak',events))

    def test_missing_child_and_partial_allocator_campaign_rejected(self):
        self.assertTrue(validate_events('soak',self.events()[:2]+self.events()[3:]))
        events=self.events();events[0]['detail']='mallocAll {}'
        self.assertEqual(validate_events('mallocAll',events,malloc_names=['fuzz.test']),[])
        self.assertTrue(validate_events('mallocAll',events,malloc_names=['fuzz.test','misuse.test']))
        self.assertTrue(validate_events('soak',[]))

    def test_explicit_short_timeout_never_satisfies_default(self):
        events=self.events();events[-1]['elapsedMs']=1000;events[-2]['elapsedMs']=1000
        self.assertEqual(validate_events('soak',events,1),[])
        self.assertTrue(validate_events('soak',events))


if __name__=='__main__':unittest.main()
