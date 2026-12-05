using Bond.Author;

namespace Bond.Tests
{
    static class SpokenNumberTests
    {
        static void Says(string heard, string sent)
        {
            T.Equal(sent, SpokenNumbers.Digits(heard), "'" + heard + "'");
        }

        public static void Spoken_numbers_become_digits_and_names_stay()
        {
            T.Begin("spoken numbers become digits");
            Says("hit the beast for thirty.", "hit the beast for 30.");
            Says("Hit the beast for Thirty five", "Hit the beast for 35");
            Says("heal me for thirty-five", "heal me for 35");
            Says("stun the goblin for ninety frames", "stun the goblin for 90 frames");
            Says("boost my power by fifteen for two hundred frames", "boost my power by 15 for 200 frames");
            Says("heal the tank for a hundred and five", "heal the tank for 105");
            Says("hit me for one hundred", "hit me for 100");
            Says("hit me for seven", "hit me for 7");
            Says("hit me for zero", "hit me for 0");
            Says("hit the beast for twenty and the tank for ten", "hit the beast for 20 and the tank for 10");
            Says("attack the thorny one", "attack the thorny one");
            Says("hit the last one who attacked me", "hit the last one who attacked me");
            Says("hit a hundred beasts", "hit 100 beasts");
            Says("hit a beast", "hit a beast");
            Says("tell me a joke", "tell me a joke");
            Says("hundred", "hundred");
            Says("thirty. five", "30. 5");
            Says("hit the beast for 30", "hit the beast for 30");
            Says("", "");
            T.Equal("", SpokenNumbers.Digits(null), "null");
        }
    }
}
