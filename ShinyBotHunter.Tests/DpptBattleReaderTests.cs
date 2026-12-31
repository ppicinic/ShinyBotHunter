using ShinyBotHunter.Emulators;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Dppt;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Tests
{
    [Collection("macro-registry")]
    public class DpptBattleReaderTests
    {
        // Read from the running games at the battle menu after a switch: Pearl for Dp, Platinum for Pt.
        private const string DpParty = "BgAAAAIAAAAIRBfeAABDJ1Btkp+NvjJFEMre5jct65nwQgHWpaqD/JSdPS8Brv2GEI9CJ0lIbjhba3kC+tZx9KoJmbItGpbmHMxO+3VUWI/gDQ9KfKg08m+i0lZ/uBUh7mtWgvSgg9cwR3Mp9rDfhxGO98+LGxK0csVPKM+9Q/3zJ2B1B3SIYoP/sjWgb5+s0kwGHcqmMITrJWPe/H4LgD6Iaj1QwpN3OO/nVHw2RDQa1V+p49g7Elq5Y6ywiAdZoRFUrBeJhDZ/VdM3gWqnaajixAQYiZEQXxyuwu4XRn5e6jtNQ4o12e1NRMSye5CSVhb/3RkMHgcAAPDaj4lS2C/awN7PzQolimXeN3LnRkJxFcwbEph4iCIFzH+caA4j5h371hxW1MlY0R/Ju870nhpuL7Lh3ABuJ0DS1WOiM7GfLltn3+Imlo3qAyvXqprNVtt/MsCSdJNCjHSH+I8llbmv713Tr5k7s8ELCP3LuBNn2E5KPxBMif4oUrTR4+qBxdNLGYZCmQVyNd0n32JrcFgcxbqKwuIlivI/YYhwhqZ7Sz55Fy4BAwvFTq/JjppIzvRh4U7DNs/Xe73LPA1KCPSeKDarRzeFUdmsuXCigcUAvfQXJzaL/S4ReSK0Agv8";
        private const string DpBattler0 = "jAEHAAYABwAGAAUAIQAtAAAAAABPO5gIBgYGBgYGBgYUAAAAAAIAMwAAAAAjKAAAAAAAAAJGPQE+ASsBPAE2AUMB//8AAAAAAAD//w0AAAANAAAAOgFMAU0BUAH//wAAAAD//wkAAAAZDB4H";
        private const string DpBattler1 = "SgATABYACAAKAAsAIQBvACwBjQEg0qUGBgYGBgYGBgbIAAAABQQABQAAAAAiKA8UAAAAAAhGMQEvATkBLgE/AS4BLwH//wAAAAD//xgAAAAYAAAAAAAAAAAAAAAAAAAAAAD//zoBAABRBgyy";
        private const string DpWild = "AQAAAFEGDLIAAJcdkELlImj/Z2yozrvP50MBJGa8ni+VCWytvTw8NBzgIUwOjT3s7VCjk2TeFX3CO1YiquWngasd30u6np2NQYyqbWBO8duZ7613ZX+sDIjoRelgps5ikx3yfb33ejvpGTiIGYns+5mrVkEzDKm7YOlpXeEKB3htorFvVPAnuk4Tp2Cx7HuNKp+db8+wU1fEad7HQqXB8ajQZapo9ETNCEti+IFDIzOfrR4CaIiZc6jIQR5Vmh/4IL5flQPp9AVoW0XjOhstpQXIXNHs0SjZ4pt1GO5+iFBO7TRMvQX3I2QURj/o+qlf";
        private const string PtParty = "BgAAAAIAAABBnPonAADBxeExq8c+8g6lj7CdK9u71dpNdU8S4LNyHeG5s4ILRblqWTdu+ATZpTlYaXe0FW5/uAlXVBGIeRbMrdy/SO6EvoCQSzMraAN9qnb0RfhMVAB05lpy0U+FDbNCPst/HUHkU9mb8cTvX8xPZR95RyqswcG/tRt46MRKOf+mUiTTdKEBlrxpNBZtRkTVgIvLxmxzUIEZyB80/v1XJGwAPC/I6t0YY4Y29L6B89gFdjcw+ttMseZms7Fhgda6u4XX/pBVNer6u/sRuwlMLlqQsijypDizyiDOnC7AFoWKj+4Jwb69QqnYpCOwpHEAACedw6L2SP7YtTkoXVFLiTt/JobGecJASiCv+ZsOZIjeSMpCnoDR0sQig73v/0r/7ljU4do2ek9Pyo97xTZ+CAbBkz4dD4oKV4i2kKB0SB92KfYjyeys1JWOoGt6e6ed90gEK+jnQxmvDNnXH+6mwsdusGCtkb1UFLaWwQ5y1rIA6vTcriWUUB7eGwDb7JpR9bzeFXfWKTVaS9uSs7kQtfE66/JuC8fESyeftrtrkOfBErvaCLhqQeY/q2jQpr6DQBTkDgnLawZ5wi+arPp8VObqG8rV9MCMf56CoD9PfCKgOmxRhXoN";
        private const string PtBattler0 = "jAEHAAYABwAFAAYAIQAtAAAAAADlp3AeBgYGBgYGBgYUAAAAAAIAMwAAAAAiJwAAAAAAAAJGPQE+ASsBPAE2AUMB//8AAAAAAAD//w0AAAANAAAAOgFMAU0BUAH//wAAAAD//wkAAAAjsKRx";
        private const string PtBattler1 = "KQAKAAgACQAIAAkAjQAwAAAAAADCDqIQBgYGBgYGBgZLAAAAAwIAJwAAAAAPEwAAAAAAAAVGRAE/ASwBKwE+Af//AAAAAAAAAAD//xMAAAATAAAAAAAAAAAAAAAAAAAAAAD//30AAADNkQCn";
        private const string PtWild = "AQAAAM2RAKcAABOYYaA+53xZsP5jzmNwQ/nOk7KkaYZp+S8LMq76uBXuow7MAaj6G+ZmtCy3Hgik5mHeQw6YDlgHwEVKT5VBBrzBzYun+m90FM8vQpdZd6gWzlQKPeCJKJe47/nSGdSuM2gtO7rGjCJVnoymDEdaU1XDOecIW2MoQ5RneD7M+3nD5bo4GSleBoLOkUBjGcd2cOAO/+R52WOFDxEi7A1i0mBFX4HEyAiufXgr9kz1CoAfw14HuQre2G/5tCfdTJvBR63RCXn7d74LVlv+Ca4FebQ8CuyYWCGBXpYAGf2SAwTyjqSzkMy2";

        // The battle's party, its four slots, at the move prompt (state 21): Diamond for Dp, Platinum for Pt.
        private const string DpLeadLearns = "BgAAAAQAAAAIRBfeAAANLARtSr7W0FFaHzwbhOj4eRp8xtzzDbmnwXqt0kDbCvSq4mIBsSn1VBsZdMzn6Odaxmw+8kBNpt+eTi8phd25Bhpd+XGLmfGkiR16wIXdhEoQ1ja+3ddWb8d9f/GaidDruG4uSV5ggPqkZpnyCZnLoIMVnCQRyDj65gMz2diMrJbK0kwGHcqmMITrJWPe/H4LgD6Iaj1QwpN3OO/nVHw2RDQa1V+p49g7Elq5Y6ywiAdZoRFUrBeJhDZ/VdM3gWqnaajixAQYiZEQXxyuwu4XRn5e6jtNQ4o12e1NRMSye5CSVhb/3RkMHgcAAPHaRMsxnalaPs+tuWb5Vcq8B2z3YjFJcADQcyV3EaQwQd8CzMQPPULcd9Y8R71Px7iVwX0+SpXn24r3y2u8XDUAYR+METs/6ZrjvFLMkErvLUJbBObhUlzcVwn86TOW2gVuTS1YHH22uy4QblLNvN6Bo3TTUcXeUbi+7mEu9UTnUirR4+qBxdNLGYZCmQVyNd0n32JrcFgcxbqKwuIlivI/YYhwhqZ7Sz55Fy4BAwvFTq/JjppIzvRh4U7DNs/Xe73LPA1KCPSeKDarRzeFUdmsuXCigcUAvfQXJzaL/S4ReSK0Agv8GQweBwAAwvmyu9mRbf8I5Yj8G8AR1AW8VlCfum7qcEGm3k60ivOjdIQdqDa1+1aG4Vxz8TJ8f3qxIoL8gY3xmumjNDOIKgZoBoSozfiCo5I47aOfTGvnF5ujbGblKz7CIoP38H2tlJ+JAGh01TKOibhHKWCCpcZ3JTsXZVNzbTrFqdmWDn32jNHj6oHF000ZhkKZBXI13SffYmtwWBzFuorC4iWK8j9hiHCGpntLPnkXLgEDC8VOr8mOmkjO9GHhTsM2z9d7vcs8DUoI9J4oNqtHN4VR2ay5cKKBxQC99BcnNov9LhF5IrQCC/wZDB4HAADx2kTLMZ2pWj7Prblm+VXKvAds92IxSXAA0HMldxGkMEHfAszEDz1C3HfWPEe9T8e4lcF9PkqV59uK98trvFw1AGEfjBE7P+ma47xSzJBK7y1CWwTm4VJc3FcJ/OkzltoFbk0tWBx9trsuEG5SzbzegaN001HF3lG4vu5hLvVE51Iq0ePqgcXTSxmGQpkFcjXdJ99ia3BYHMW6isLiJYryP2GIcIame0s+eRcuAQMLxU6vyY6aSM70YeFOwzbP13u9yzwNSgj0nig2q0c3hVHZrLlwooHFAL30Fyc2i/0uEXkitAIL/A==";
        private const string DpSlot3Learns = "BgAAAAQAAAAIRBfeAAASLOW0d4sjUnE0wdlpp5aAzyVeFmqfRX+nql1wyu1m5DuIlFShTNG08TW68g6pFxpUxYypYjnaVTzaGdo9DfyD7dGpiZ88+7ntGXypA68jkByET/ZAZ8LbQILvjTu9Lli+OQtCawVMovW4GOKQ4sdc8YzAcXCSFJgNLfLLRvztW5gY0kwGHcumMoTpJXze/X4IgDyIaT1QwpN3OO/nVHw2RDQa1V+p49g7Elq5Y6ywiAdZoRFUrBeJhDZ/VdM3gWqnaajixAQYiZEQXxyuwu4XRn5e6jtNQ4o12e1NRMSye5CSVhb/3RkMHgcAAPHaRMsxnalaPs+tuWb5Vcq8B2z3YjFJcADQcyV3EaQwQd8CzMQPPULcd9Y8R71Px7iVwX0+SpXn24r3y2u8XDUAYR+METs/6ZrjvFLMkErvLUJbBObhUlzcVwn86TOW2gVuTS1YHH22uy4QblLNvN6Bo3TTUcXeUbi+7mEu9UTnUirR4+qBxdNLGYZCmQVyNd0n32JrcFgcxbqKwuIlivI/YYhwhqZ7Sz55Fy4BAwvFTq/JjppIzvRh4U7DNs/Xe73LPA1KCPSeKDarRzeFUdmsuXCigcUAvfQXJzaL/S4ReSK0Agv8GQweBwAA9vnqF9AY+xa6PLfbWcs8TRf1IY9jTE1e1f8+lvOH9clN2HpXdDe+2+XNmDrDZEpydQn/r3QrEJzoncEt1CA7+mKtUPvBzmze+Gnsp1CJHP5wyIrS74ULXydZ/eXIiJuW+XRRAkH2ppIk8w89kwlei+ELZnNKv4gf/t96QeCAWCMLhdHj6oHC01cZmEKVBXw11ifRYmlwWBzFuorC4iWK8j9hiHCGpntLPnkXLgEDC8VOr8mOmkjO9GHhTsM2z9d7vcs8DUoI9J4oNqtHN4VR2ay5cKKBxQC99BcnNov9LhF5IrQCC/wZDB4HAADx2kTLMZ2pWj7Prblm+VXKvAds92IxSXAA0HMldxGkMEHfAszEDz1C3HfWPEe9T8e4lcF9PkqV59uK98trvFw1AGEfjBE7P+ma47xSzJBK7y1CWwTm4VJc3FcJ/OkzltoFbk0tWBx9trsuEG5SzbzegaN001HF3lG4vu5hLvVE51Iq0ePqgcXTSxmGQpkFcjXdJ99ia3BYHMW6isLiJYryP2GIcIame0s+eRcuAQMLxU6vyY6aSM70YeFOwzbP13u9yzwNSgj0nig2q0c3hVHZrLlwooHFAL30Fyc2i/0uEXkitAIL/A==";
        private const string DpShareHolderLearns = "BgAAAAQAAAAIRBfeAABWK0JmDZz1ProAg8yZEfOL34K7WpQGpsgQpYidFFPj8KtuOjb0yGU8qIbdYtLeM7tnhdUgWu/XWda7410Od8FtFpwf9YX9D4jstd1wQlk86EKBKDNQX9ci3xE3PCHnTNJ457+KQ5FWqrtiLJtz3hAKyWFyqZJOmFQVr/jO37k6kEtw0kwGHcWmNYTuJWHe+n4KgCGIdD1QwpN3OO/nVHw2RDQa1V+p49g7Elq5Y6ywiAdZoRFUrBeJhDZ/VdM3gWqnaajixAQYiZEQXxyuwu4XRn5e6jtNQ4o12e1NRMSye5CSVhb/3RkMHgcAAPHaRMsxnalaPs+tuWb5Vcq8B2z3YjFJcADQcyV3EaQwQd8CzMQPPULcd9Y8R71Px7iVwX0+SpXn24r3y2u8XDUAYR+METs/6ZrjvFLMkErvLUJbBObhUlzcVwn86TOW2gVuTS1YHH22uy4QblLNvN6Bo3TTUcXeUbi+7mEu9UTnUirR4+qBxdNLGYZCmQVyNd0n32JrcFgcxbqKwuIlivI/YYhwhqZ7Sz55Fy4BAwvFTq/JjppIzvRh4U7DNs/Xe73LPA1KCPSeKDarRzeFUdmsuXCigcUAvfQXJzaL/S4ReSK0Agv8GQweBwAA8dpEyzGdqVo+z625ZvlVyrwHbPdiMUlwANBzJXcRpDBB3wLMxA89Qtx31jxHvU/HuJXBfT5KlefbivfLa7xcNQBhH4wROz/pmuO8UsyQSu8tQlsE5uFSXNxXCfzpM5baBW5NLVgcfba7LhBuUs283oGjdNNRxd5RuL7uYS71ROdSKtHj6oHF00sZhkKZBXI13SffYmtwWBzFuorC4iWK8j9hiHCGpntLPnkXLgEDC8VOr8mOmkjO9GHhTsM2z9d7vcs8DUoI9J4oNqtHN4VR2ay5cKKBxQC99BcnNov9LhF5IrQCC/wZDB4HAADP+s3W/RROAzQAAZejXgm9KSgYGm/7ZF85o/9sdqczqw/CWL1Mf4e2B3j9zQ/BVvCmdnAM0ZjiE81Hw7sSmfrXcqdrByqrXjlWp+B81//GhQ1v8LOlunu0FQX+JCqMCfyk5ZmT88HPTsrv8HPvgx4oetO+IVMgjRX8jWh/8vP5bGSL0ePqgcLTVRmYQpUFfDXWJ9FiaXBYHMW6isLiJYryP2GIcIame0s+eRcuAQMLxU6vyY6aSM70YeFOwzbP13u9yzwNSgj0nig2q0c3hVHZrLlwooHFAL30Fyc2i/0uEXkitAIL/A==";
        private const string PtLeadLearns = "BgAAAAQAAABBnPonAAB8z0I0UKqjO8W8NeaprLr7v35+61urqL+IJ39jmYyWr2g93A2pCn4W6S+fGBSoy8SIh4hLcwazhOMecwqtToGrH8q/uHmuSDFnWSWOauOVRNHZKGhFUnGXE0QAuaPUGm8H1rPdxIa3Mu7/oHP/PdE1932sF1bngq9a9sV/JOpR6583lrxpNBltSETbgIrLxWxsUIIZyx80/v1XJGwAPC/I6t0YY4Y29L6B89gFdjcw+ttMseZms7Fhgda6u4XX/pBVNer6u/sRuwlMLlqQsijypDizyiDOnC7AFoWKj+4Jwb69QqnYpCOwpHEAACidmeSZC3xYjBfJSC4fQpdd9oDWlbEYpVN3WikM7QoKvSkzAl68Ke0DIHbWcj725PGg6Il/McnAd2hwtKDMRvvvHpUEMRTqFsk7sBCeQt5zUw2oIjnBzxbr3bTj8EfyRdnqvIUay9212Kka0Kg4y+TkS+ul+kjLjSELcWBUQvm+6mrcriWUUB7eGwDb7JpR9bzeFXfWKTVaS9uSs7kQtfE66/JuC8fESyeftrtrkOfBErvaCLhqQeY/q2jQpr6DQBTkDgnLawZ5wi+arPp8VObqG8rV9MCMf56CoD9PfCKgOmxRhXoNI7CkcQAA+rzN3K5lffl3IEsalZiWWWNUczlNRhNSJuRh0CAXgHoWk19GdxjIjsSw6ZbZ2G6GuupK5KDM9mJX/dxwSgQpGzjfcYq2DnZVldGg/WHyZbQ6JAagYqYrY8ayOx2yGnK7sJMria4X/PxEoZcJUiq/0U0yuT3UT+Sfa2WxqXgyYVkYRNyuJZRQHtobANvsmlH1vN4Vd9YpNVpL25KzuRC18Trr8m4Lx8RLJ5+2u2uQ58ESu9oIuGpB5j+raNCmvoNAFOQOCctrBnnCL5qs+nxU5uobytX0wIx/noKgP098IqA6bFGFeg0jsKRxAAAonZnkmQt8WIwXyUguH0KXXfaA1pWxGKVTd1opDO0KCr0pMwJevCntAyB21nI+9uTxoOiJfzHJwHdocLSgzEb77x6VBDEU6hbJO7AQnkLec1MNqCI5wc8W69204/BH8kXZ6ryFGsvdtdipGtCoOMvk5EvrpfpIy40hC3FgVEL5vupq3K4llFAe3hsA2+yaUfW83hV31ik1WkvbkrO5ELXxOuvybgvHxEsnn7a7a5DnwRK72gi4akHmP6to0Ka+g0AU5A4Jy2sGecIvmqz6fFTm6hvK1fTAjH+egqA/T3wioDpsUYV6DQ==";
        private const string PtSlot3Learns = "BgAAAAQAAABBnPonAACBz2J/BXkuvOViDkz3z8UDFI5gO+lG0HWIEEEmkDEYia8a9f/JpxnYTEr8hlZvnJKChujWgw5AND9aPbXB1qF15oHrSNBfq26+6Ya/p8hcUKRNvyfDuVoc5P5ux+32v/baVlbxJSxkVOMT9iheFAzHIYcBQqFk1g5tTDQYkQWxoqGFlrxpNBZtRkTVgIvLxmxzUIEZyB80/v1XJGwAPC/I6t0YY4Y29L6B89gFdjcw+ttMseZms7Fhgda6u4XX/pBVNer6u/sRuwlMLlqQsijypDizyiDOnC7AFoWKj+4Jwb69QqnYpCOwpHEAACidmeSZC3xYjBfJSC4fQpdd9oDWlbEYpVN3WikM7QoKvSkzAl68Ke0DIHbWcj725PGg6Il/McnAd2hwtKDMRvvvHpUEMRTqFsk7sBCeQt5zUw2oIjnBzxbr3bTj8EfyRdnqvIUay9212Kka0Kg4y+TkS+ul+kjLjSELcWBUQvm+6mrcriWUUB7eGwDb7JpR9bzeFXfWKTVaS9uSs7kQtfE66/JuC8fESyeftrtrkOfBErvaCLhqQeY/q2jQpr6DQBTkDgnLawZ5wi+arPp8VObqG8rV9MCMf56CoD9PfCKgOmxRhXoNI7CkcQAAHL5pXuHh7WibRRQHMZhtDrrNuFJwJcE6I66j9yJH1MMRtckQbMAwewitQfXgoM0nYa+RKfgFGVlScNci5NBS5muJIzY5PMuqjoGwuazjgibSYTwI3aRpgEAeF2KD3+h2n8MACSKB5aZOKEuBRFYbtr5O8qTGquQ4sEXCMidpEeVv8NyuJZRXHtwbHtvmml/1sN4Xd9gpNVpL25KzuRC18Trr8m4Lx8RLJ5+2u2uQ58ESu9oIuGpB5j+raNCmvoNAFOQOCctrBnnCL5qs+nxU5uobytX0wIx/noKgP098IqA6bFGFeg0jsKRxAAAonZnkmQt8WIwXyUguH0KXXfaA1pWxGKVTd1opDO0KCr0pMwJevCntAyB21nI+9uTxoOiJfzHJwHdocLSgzEb77x6VBDEU6hbJO7AQnkLec1MNqCI5wc8W69204/BH8kXZ6ryFGsvdtdipGtCoOMvk5EvrpfpIy40hC3FgVEL5vupq3K4llFAe3hsA2+yaUfW83hV31ik1WkvbkrO5ELXxOuvybgvHxEsnn7a7a5DnwRK72gi4akHmP6to0Ka+g0AU5A4Jy2sGecIvmqz6fFTm6hvK1fTAjH+egqA/T3wioDpsUYV6DQ==";
        private const string PtShareHolderLearns = "BgAAAAQAAABBnPonAAD1zt+EEAbteXg5Qih385wivuCgfmWDsaeKlILVhk743fjmZox+cbWkTmdp9IwKvg8po2WevjLBAB/cCweI9C5a02Q+gmb6ywr8kfGQ/rUTlKqmOzMDnqaS+Y9uM882qSC2P2HFQRwco2LiYhw9ZQzkCYCzoGSwqqFdmhxspwU5lGj9lrxpNBhtSkTZgInLw2xuUIMZzR80/v1XJGwAPC/I6t0YY4Y29L6B89gFdjcw+ttMseZms7Fhgda6u4XX/pBVNer6u/sRuwlMLlqQsijypDizyiDOnC7AFoWKj+4Jwb69QqnYpCOwpHEAACidmeSZC3xYjBfJSC4fQpdd9oDWlbEYpVN3WikM7QoKvSkzAl68Ke0DIHbWcj725PGg6Il/McnAd2hwtKDMRvvvHpUEMRTqFsk7sBCeQt5zUw2oIjnBzxbr3bTj8EfyRdnqvIUay9212Kka0Kg4y+TkS+ul+kjLjSELcWBUQvm+6mrcriWUUB7eGwDb7JpR9bzeFXfWKTVaS9uSs7kQtfE66/JuC8fESyeftrtrkOfBErvaCLhqQeY/q2jQpr6DQBTkDgnLawZ5wi+arPp8VObqG8rV9MCMf56CoD9PfCKgOmxRhXoNI7CkcQAAKJ2Z5JkLfFiMF8lILh9Cl132gNaVsRilU3daKQztCgq9KTMCXrwp7QMgdtZyPvbk8aDoiX8xycB3aHC0oMxG++8elQQxFOoWyTuwEJ5C3nNTDagiOcHPFuvdtOPwR/JF2eq8hRrL3bXYqRrQqDjL5ORL66X6SMuNIQtxYFRC+b7qatyuJZRQHt4bANvsmlH1vN4Vd9YpNVpL25KzuRC18Trr8m4Lx8RLJ5+2u2uQ58ESu9oIuGpB5j+raNCmvoNAFOQOCctrBnnCL5qs+nxU5uobytX0wIx/noKgP098IqA6bFGFeg0jsKRxAAD1vnIhbt14RhmZrsP3LT7+zACv3X3S2DuHYWTOpWYTpdSeLHmkCRlWqlmmiCz92qWTHAKGVmvkyDga2bAjSQ3Ae4MUQgkbmc0lwryMNVg4PW8EoumS2drVLrIYoeXiV9xKNEiarUwCYxMlLNin0NtSVxY6ct876C6u87BwOdyyLsj23K4llFcewBse2+aaX/Ww3hd32Ck1WkvbkrO5ELXxOuvybgvHxEsnn7a7a5DnwRK72gi4akHmP6to0Ka+g0AU5A4Jy2sGecIvmqz6fFTm6hvK1fTAjH+egqA/T3wioDpsUYV6DQ==";

        private const uint Fs = 0x02100000;
        private const uint Slots = 0x02110000;
        private const uint App = 0x02120000;
        private const uint BattleSystem = 0x02130000;
        private const uint BattleContext = 0x02140000;
        private const uint BattleParty = 0x02150000;
        private const uint Setup = 0x02160000;
        private const uint WildParty = 0x02170000;
        private const uint ExperienceTask = 0x021A0000;
        private const uint Scene = 0x02180000;
        private const uint EvolvingPokemon = 0x02190000;
        private const uint Battler0 = BattleContext + 0x2D40;
        private const uint Battler1 = Battler0 + 0xC0;
        private const uint PartySlot0 = BattleParty + 0x08;
        private const int SlotSize = 0xEC;

        private const ushort Starly = 396;

        private static readonly TimeSpan Window = TimeSpan.FromSeconds(5);

        public DpptBattleReaderTests()
        {
            Directory.SetCurrentDirectory(RepoPaths.AppProject);
        }

        private static DpptPointerService TableOf(string game) => game == "Dp" ? DpptPointerService.Dp : DpptPointerService.Pt;

        private static uint FieldSystemOf(string game) => game == "Dp" ? 0x021C5A08u : 0x021C07DCu;

        private static ushort LeadOf(string game) => (ushort)(game == "Dp" ? 393 : 390);

        private static FakeMemoryClient OpenApp(string game)
        {
            FakeMemoryClient memory = new();
            memory.Place(FieldSystemOf(game), BitConverter.GetBytes(Fs));
            memory.Place(Fs, BitConverter.GetBytes(Slots));
            memory.Place(Slots + 0x04, BitConverter.GetBytes(App));
            return memory;
        }

        private static FakeMemoryClient Battle(string game)
        {
            bool dp = game == "Dp";
            FakeMemoryClient memory = OpenApp(game);
            memory.Place(App + 0x1C, BitConverter.GetBytes(BattleSystem));
            memory.Place(BattleSystem + 0x30, BitConverter.GetBytes(BattleContext));
            memory.Place(BattleSystem + 0x68, BitConverter.GetBytes(BattleParty));
            memory.Place(App + 0x18, BitConverter.GetBytes(Setup));
            memory.Place(Setup + 0x08, BitConverter.GetBytes(WildParty));
            memory.Place(Battler0, Convert.FromBase64String(dp ? DpBattler0 : PtBattler0));
            memory.Place(Battler1, Convert.FromBase64String(dp ? DpBattler1 : PtBattler1));
            memory.Place(BattleParty, Convert.FromBase64String(dp ? DpParty : PtParty));
            memory.Place(WildParty + 0x04, Convert.FromBase64String(dp ? DpWild : PtWild));
            return memory;
        }

        private static FakeMemoryClient LearningBattle(string game, string party, uint bits, int start, int move)
        {
            FakeMemoryClient memory = OpenApp(game);
            memory.Place(App + 0x1C, BitConverter.GetBytes(BattleSystem));
            memory.Place(BattleSystem + 0x30, BitConverter.GetBytes(BattleContext));
            memory.Place(BattleSystem + 0x68, BitConverter.GetBytes(BattleParty));
            memory.Place(BattleContext + 0xA4, BitConverter.GetBytes(bits));
            memory.Place(BattleContext + 0x178, BitConverter.GetBytes(ExperienceTask));
            memory.Place(ExperienceTask + 0x40, BitConverter.GetBytes(move));
            memory.Place(ExperienceTask + 0x48, BitConverter.GetBytes(start));
            memory.Place(BattleParty, Convert.FromBase64String(party));
            return memory;
        }

        private static async Task<PokemonData> AssertLearnerAsync(string game, FakeMemoryClient memory, int slot, int move)
        {
            (PokemonData learner, int offered) = await DpptBattleReader.ReadBattleLearnerAsync(BotOver(memory, game), TableOf(game), Window, CancellationToken.None);

            Assert.Equal(move, offered);
            Assert.Equal(BitConverter.ToUInt32(memory.PlacedBytes((uint)(PartySlot0 + slot * SlotSize), 4)), learner.PID);
            AssertOneRequestWithinTheLimits(memory);
            return learner;
        }

        private static FakeBot BotOver(FakeMemoryClient memory, string game, Action? afterRead = null)
        {
            PokemonMetadataService metadata = new(null!);
            foreach (int id in (int[])[41, 74, 390, 393, Starly])
            {
                metadata.Seed(new PokemonMetadata { Id = id, PokemonName = $"Pokemon {id}", PokeApiName = $"pokemon-{id}" });
            }
            return new(Task.CompletedTask, game == "Dp" ? DpptProfile.CreateDp(metadata) : DpptProfile.CreatePt(metadata))
            {
                ChainBlocks = blocks =>
                {
                    ChainBlockResult[] read = memory.ReadChainBlocksAsync(blocks).Result;
                    afterRead?.Invoke();
                    return read;
                },
                State = new DpptStateReader(memory, TableOf(game)),
            };
        }

        private static void AssertOneRequestWithinTheLimits(FakeMemoryClient memory)
        {
            (IReadOnlyList<ChainBlockRequest> blocks, _) = Assert.Single(memory.ChainReads);
            Assert.All(blocks, block =>
            {
                Assert.InRange(block.Hops.Length, 0, 8);
                Assert.InRange(block.Length, 1, 0x1000);
            });
            Assert.Empty(memory.ByteReads);
            Assert.Empty(memory.PointerReads);
            Assert.Null(memory.LastPartyRead);
        }

        [Theory]
        [InlineData("Dp", 74, 24, 35, 40)]
        [InlineData("Pt", 41, 19, 34, 39)]
        public async Task State_AfterASwitch_IsTheBattlerAndTheUnmovedParty(string game, int wild, int wildHp, int tacklePp, int growlPp)
        {
            FakeBot bot = BotOver(Battle(game), game);

            PokemonBattleState state = await DpptBattleReader.ReadStateAsync(bot, TableOf(game), Window, CancellationToken.None);

            Assert.Equal([LeadOf(game), Starly], state.PartyPokemon.Select(p => p.Species));
            Assert.Same(state.PartyPokemon[1], state.ActivePokemon.Pokemon);
            Assert.Equal((Starly, 13, 13), (state.ActivePokemon.Species, state.ActivePokemon.HP, state.ActivePokemon.MaxHP));
            Assert.Equal((wild, wildHp), (state.EnemyPokemon.Species, state.EnemyPokemon.HP));
            Assert.Equal(state.EnemyPokemon.PID, state.EnemyPokemon.Pokemon.PID);
            Assert.Equal([(33, tacklePp), (45, growlPp), (0, 0), (0, 0)], state.Moves.Select(m => (m.Id, m.PP)));
        }

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task State_HpAndPpAreTheBattlers(string game)
        {
            FakeMemoryClient memory = Battle(game);
            memory.Place(Battler0 + 0x4C, [7, 0]);
            memory.Place(Battler0 + 0x2C, [3, 2]);
            FakeBot bot = BotOver(memory, game);

            PokemonBattleState state = await DpptBattleReader.ReadStateAsync(bot, TableOf(game), Window, CancellationToken.None);

            Assert.Equal(7, state.ActivePokemon.HP);
            Assert.Equal([3, 2, 0, 0], state.Moves.Select(m => m.PP));
        }

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task State_IsOneRequestWithinTheEmulatorsLimits(string game)
        {
            FakeMemoryClient memory = Battle(game);

            await DpptBattleReader.ReadStateAsync(BotOver(memory, game), TableOf(game), Window, CancellationToken.None);

            AssertOneRequestWithinTheLimits(memory);
        }

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task State_CorruptOnce_IsReadAgain(string game)
        {
            FakeMemoryClient memory = Battle(game);
            uint inSlot1 = PartySlot0 + SlotSize + 0x20;
            byte[] whole = memory.PlacedBytes(inSlot1, 1);
            memory.Place(inSlot1, [(byte)(whole[0] ^ 1)]);
            FakeBot bot = BotOver(memory, game, afterRead: () => memory.Place(inSlot1, whole));

            PokemonBattleState state = await DpptBattleReader.ReadStateAsync(bot, TableOf(game), Window, CancellationToken.None);

            Assert.Equal(2, memory.ChainReads.Count);
            Assert.Equal(Starly, state.PartyPokemon[1].Species);
        }

        [Theory]
        [InlineData("Dp")]
        [InlineData("Pt")]
        public async Task State_NeverReadable_ThrowsNamingTheBlock(string game)
        {
            FakeMemoryClient memory = Battle(game);
            memory.Place(App + 0x1C, [0, 0, 0, 0]);
            FakeBot bot = BotOver(memory, game);

            GameStateTimeoutException thrown = await Assert.ThrowsAsync<GameStateTimeoutException>(
                () => DpptBattleReader.ReadStateAsync(bot, TableOf(game), TimeSpan.FromMilliseconds(1), CancellationToken.None));

            Assert.Equal("the battle state (the battlers did not read: NullPointer at hop 3)", thrown.WaitingFor);
        }

        [Theory]
        [InlineData("Dp", DpLeadLearns, 145, 8)]
        [InlineData("Pt", PtLeadLearns, 52, 7)]
        public async Task BattleLearner_TheLead(string game, string party, int move, int level)
        {
            FakeMemoryClient memory = LearningBattle(game, party, bits: 5, start: 0, move);

            PokemonData learner = await AssertLearnerAsync(game, memory, slot: 0, move);

            Assert.Equal((LeadOf(game), level), (learner.Species, learner.Level));
            Assert.Equal([55, 45, 33, 1], learner.Moves.Select(m => m.Id));
        }

        [Theory]
        [InlineData("Dp", DpSlot3Learns)]
        [InlineData("Pt", PtSlot3Learns)]
        public async Task BattleLearner_SearchStartsBeforeTheLearner(string game, string party)
        {
            FakeMemoryClient memory = LearningBattle(game, party, bits: 4, start: 1, move: 98);

            PokemonData learner = await AssertLearnerAsync(game, memory, slot: 2, move: 98);

            Assert.Equal((Starly, 5), (learner.Species, learner.Level));
            Assert.Equal([33, 45, 10, 43], learner.Moves.Select(m => m.Id));
        }

        [Theory]
        [InlineData("Dp", DpShareHolderLearns)]
        [InlineData("Pt", PtShareHolderLearns)]
        public async Task BattleLearner_ExpShareHolderWithoutTheBit(string game, string party)
        {
            FakeMemoryClient memory = LearningBattle(game, party, bits: 0, start: 1, move: 98);

            PokemonData learner = await AssertLearnerAsync(game, memory, slot: 3, move: 98);

            Assert.Equal((216, 5), (learner.HeldItem, learner.Level));
        }

        [Theory]
        [InlineData("Dp", DpSlot3Learns)]
        [InlineData("Pt", PtSlot3Learns)]
        public async Task BattleLearner_ASlotBeforeTheStartIsPassedOver(string game, string party)
        {
            FakeMemoryClient memory = LearningBattle(game, party, bits: 5, start: 1, move: 98);

            await AssertLearnerAsync(game, memory, slot: 2, move: 98);
        }

        [Theory]
        [InlineData("Dp", 232, 55, 45, 33, 145)]
        [InlineData("Pt", 183, 55, 45, 33, 52)]
        public async Task EvolutionLearner_IsTheScenesPokemon(string game, int move, int move1, int move2, int move3, int move4)
        {
            FakeMemoryClient memory = OpenApp(game);
            memory.Place(App + 0x18, BitConverter.GetBytes(Setup));
            memory.Place(Setup + 0x198, BitConverter.GetBytes(Scene));
            memory.Place(Scene + 0x28, BitConverter.GetBytes(EvolvingPokemon));
            memory.Place(Scene + 0x6C, BitConverter.GetBytes(move));
            memory.Place(EvolvingPokemon, Convert.FromBase64String(game == "Dp" ? DpParty : PtParty)[0x08..(0x08 + SlotSize)]);

            (PokemonData learner, int offered) = await DpptBattleReader.ReadEvolutionLearnerAsync(BotOver(memory, game), TableOf(game), Window, CancellationToken.None);

            Assert.Equal(move, offered);
            Assert.Equal((LeadOf(game), 8), (learner.Species, learner.Level));
            Assert.Equal([move1, move2, move3, move4], learner.Moves.Select(m => m.Id));
            AssertOneRequestWithinTheLimits(memory);
        }
    }
}
